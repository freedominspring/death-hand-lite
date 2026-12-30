using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;

namespace DeadSignalNative
{
    internal sealed class DeadSignalOpenGlFunctionStatus
    {
        public bool Loaded;
        public bool Ready;
        public int RequiredLoaded;
        public int RequiredMissing;
        public int OptionalLoaded;
        public int OptionalMissing;
        public string LoadedRequiredFunctions = "";
        public string MissingRequiredFunctions = "";
        public string LoadedOptionalFunctions = "";
        public string MissingOptionalFunctions = "";
    }

    internal sealed class DeadSignalOpenGlFunctionLoader
    {
        private static readonly string[] RequiredFunctions = new string[]
        {
            "glGetError"
        };

        private static readonly string[] OptionalFunctions = new string[]
        {
            "glActiveTexture",
            "glGenFramebuffers", "glBindFramebuffer", "glDeleteFramebuffers", "glCheckFramebufferStatus",
            "glFramebufferTexture2D", "glGenRenderbuffers", "glBindRenderbuffer", "glDeleteRenderbuffers",
            "glRenderbufferStorage", "glFramebufferRenderbuffer", "glDepthFunc", "glDepthMask", "glClearDepth",
            "glAttachShader",
            "glBindBuffer",
            "glBindTexture",
            "glBindVertexArray",
            "glBlendFunc",
            "glBufferData",
            "glBufferSubData",
            "glBegin",
            "glColor4f",
            "glCompileShader",
            "glCreateProgram",
            "glCreateShader",
            "glDeleteBuffers",
            "glDeleteProgram",
            "glDeleteShader",
            "glDeleteTextures",
            "glDeleteVertexArrays",
            "glDisable",
            "glDisableVertexAttribArray",
            "glDrawArrays",
            "glDrawElements",
            "glEnd",
            "glEnable",
            "glEnableVertexAttribArray",
            "glGenBuffers",
            "glGenerateMipmap",
            "glGenTextures",
            "glGenVertexArrays",
            "glGetAttribLocation",
            "glGetIntegerv",
            "glGetProgramInfoLog",
            "glGetProgramiv",
            "glGetShaderInfoLog",
            "glGetShaderiv",
            "glGetUniformLocation",
            "glLinkProgram",
            "glLoadIdentity",
            "glMatrixMode",
            "glMapBufferRange",
            "glOrtho",
            "glPixelStorei",
            "glReadPixels",
            "glScissor",
            "glShaderSource",
            "glTexImage2D",
            "glTexSubImage2D",
            "glTexCoord2f",
            "glTexParameteri",
            "glUniform1f",
            "glUniform1i",
            "glUniform2f",
            "glUniform4f",
            "glUniformMatrix4fv",
            "glUnmapBuffer",
            "glUseProgram",
            "glVertex2f",
            "glVertexAttribPointer"
        };

        private static IntPtr openGl32Module = IntPtr.Zero;

        private readonly Dictionary<string, IntPtr> functions = new Dictionary<string, IntPtr>(StringComparer.Ordinal);
        private readonly List<string> loadedRequired = new List<string>();
        private readonly List<string> missingRequired = new List<string>();
        private readonly List<string> loadedOptional = new List<string>();
        private readonly List<string> missingOptional = new List<string>();
        private bool loaded;
        private GlGetErrorDelegate glGetError;

        public DeadSignalOpenGlFunctionStatus Status
        {
            get
            {
                DeadSignalOpenGlFunctionStatus status = new DeadSignalOpenGlFunctionStatus();
                status.Loaded = loaded;
                status.Ready = loaded && missingRequired.Count == 0 && glGetError != null;
                status.RequiredLoaded = loadedRequired.Count;
                status.RequiredMissing = missingRequired.Count;
                status.OptionalLoaded = loadedOptional.Count;
                status.OptionalMissing = missingOptional.Count;
                status.LoadedRequiredFunctions = JoinNames(loadedRequired);
                status.MissingRequiredFunctions = JoinNames(missingRequired);
                status.LoadedOptionalFunctions = JoinNames(loadedOptional);
                status.MissingOptionalFunctions = JoinNames(missingOptional);
                return status;
            }
        }

        public void Load()
        {
            functions.Clear();
            loadedRequired.Clear();
            missingRequired.Clear();
            loadedOptional.Clear();
            missingOptional.Clear();
            glGetError = null;

            for (int i = 0; i < RequiredFunctions.Length; i++) LoadFunction(RequiredFunctions[i], true);
            for (int i = 0; i < OptionalFunctions.Length; i++) LoadFunction(OptionalFunctions[i], false);

            IntPtr getErrorPtr;
            if (functions.TryGetValue("glGetError", out getErrorPtr) && IsUsableFunctionPointer(getErrorPtr))
            {
                glGetError = (GlGetErrorDelegate)Marshal.GetDelegateForFunctionPointer(getErrorPtr, typeof(GlGetErrorDelegate));
            }

            loaded = true;
        }

        public bool HasFunction(string name)
        {
            IntPtr pointer;
            return !string.IsNullOrEmpty(name) && functions.TryGetValue(name, out pointer) && IsUsableFunctionPointer(pointer);
        }

        public T GetDelegate<T>(string name) where T : class
        {
            IntPtr pointer;
            if (string.IsNullOrEmpty(name) || !functions.TryGetValue(name, out pointer) || !IsUsableFunctionPointer(pointer))
            {
                throw new InvalidOperationException("OpenGL function is not loaded: " + (name ?? ""));
            }
            return (T)(object)Marshal.GetDelegateForFunctionPointer(pointer, typeof(T));
        }

        public string DrainErrors(string operation)
        {
            string drained = DrainErrors(8);
            if (string.IsNullOrEmpty(drained)) return "";
            return (string.IsNullOrEmpty(operation) ? "OpenGL" : operation) + " reported " + drained;
        }

        public string DrainErrors(int maxErrors)
        {
            if (glGetError == null) return "";
            int limit = Math.Max(1, Math.Min(32, maxErrors));
            List<string> errors = new List<string>();
            for (int i = 0; i < limit; i++)
            {
                uint code = glGetError();
                if (code == DeadSignalOpenGlErrors.GL_NO_ERROR) break;
                errors.Add(DeadSignalOpenGlErrors.Name(code) + " (0x" + code.ToString("X4", CultureInfo.InvariantCulture) + ")");
            }
            return JoinNames(errors);
        }

        internal static bool IsUsableFunctionPointer(IntPtr pointer)
        {
            if (pointer == IntPtr.Zero) return false;
            long value = pointer.ToInt64();
            return value != 1 && value != 2 && value != 3 && value != -1;
        }

        private void LoadFunction(string name, bool required)
        {
            IntPtr pointer = ResolveFunction(name);
            if (!IsUsableFunctionPointer(pointer) && (name.IndexOf("Framebuffer", StringComparison.Ordinal) >= 0 ||
                name.IndexOf("Renderbuffer", StringComparison.Ordinal) >= 0))
                pointer = ResolveFunction(name + "EXT");
            if (IsUsableFunctionPointer(pointer))
            {
                functions[name] = pointer;
                if (required) loadedRequired.Add(name);
                else loadedOptional.Add(name);
                return;
            }

            if (required) missingRequired.Add(name);
            else missingOptional.Add(name);
        }

        private static IntPtr ResolveFunction(string name)
        {
            IntPtr pointer = DeadSignalWglNative.wglGetProcAddress(name);
            if (IsUsableFunctionPointer(pointer)) return pointer;

            IntPtr module = OpenGl32Module;
            if (module == IntPtr.Zero) return IntPtr.Zero;
            return GetProcAddress(module, name);
        }

        private static IntPtr OpenGl32Module
        {
            get
            {
                if (openGl32Module == IntPtr.Zero) openGl32Module = LoadLibrary("opengl32.dll");
                return openGl32Module;
            }
        }

        private static string JoinNames(List<string> values)
        {
            if (values == null || values.Count == 0) return "";
            return string.Join(", ", values.ToArray());
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate uint GlGetErrorDelegate();

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string lpFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);
    }

    internal static class DeadSignalOpenGlErrors
    {
        public const uint GL_NO_ERROR = 0;
        public const uint GL_INVALID_ENUM = 0x0500;
        public const uint GL_INVALID_VALUE = 0x0501;
        public const uint GL_INVALID_OPERATION = 0x0502;
        public const uint GL_STACK_OVERFLOW = 0x0503;
        public const uint GL_STACK_UNDERFLOW = 0x0504;
        public const uint GL_OUT_OF_MEMORY = 0x0505;
        public const uint GL_INVALID_FRAMEBUFFER_OPERATION = 0x0506;

        public static string Name(uint code)
        {
            switch (code)
            {
                case GL_NO_ERROR: return "GL_NO_ERROR";
                case GL_INVALID_ENUM: return "GL_INVALID_ENUM";
                case GL_INVALID_VALUE: return "GL_INVALID_VALUE";
                case GL_INVALID_OPERATION: return "GL_INVALID_OPERATION";
                case GL_STACK_OVERFLOW: return "GL_STACK_OVERFLOW";
                case GL_STACK_UNDERFLOW: return "GL_STACK_UNDERFLOW";
                case GL_OUT_OF_MEMORY: return "GL_OUT_OF_MEMORY";
                case GL_INVALID_FRAMEBUFFER_OPERATION: return "GL_INVALID_FRAMEBUFFER_OPERATION";
                default: return "GL_ERROR_" + code.ToString(CultureInfo.InvariantCulture);
            }
        }
    }
}
