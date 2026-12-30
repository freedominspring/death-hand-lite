using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace DeadSignalNative
{
    internal static class ClientUpdatePolicy
    {
        // Publisher identity is compiled in, never supplied by a game server or another player.
        internal const string PublisherPublicKey = "<RSAKeyValue><Modulus>wZphmdF+fl7/kHnOZUNkv3ddkJ0BLvE5Rc6Ny+/gDuz1aiSVAU76dJqG2gOr2ehHndnBNkUmzn9qNql3gz8+6Eq5FcxDnPOlvMCbERAo3IlHtih3ZOrmOr+oAZGojSSVSlYkkjYhOLrNCdv41s04TIyNRWqAlZyBmBSsVVpw5EmYJXxxrh5/1bcacuVVDqxjqbOjTBEj7ak7LkrF1+8UbgubBe6qUext8L+2Z8rgSwcmiQbAdKQJ4GQ/ZoTynKpr2KwQrf+57L7QMH7fNYMfKh3N27JY6LC3e+L+GThmEOp8KTRIpAXtncG5NhPs4e9JnSnstv8xcXddDTJ6+cRVhYYkliOGAcBLBg0b9j29DuJVNPP2BAwwvPZcB2vWVTmcqwjDlnjY1tGDMvjUVydQSdiLdbxgt+4C/h9Pn34UmLkRO1MgXYfvrWfLrmY8pbbbolVfdXaIARBJqlIhBcmIGU+owhhsXOF/uP5df03EApDqfur8cZvCfYAw2J3awnDN</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
        internal const long MaximumPackageBytes = 8L * 1024 * 1024 * 1024;

        internal static bool ValidManifest(NativeUpdateManifest value, string requiredVersion, string platform)
        {
            return value != null && value.Ok && value.UpdateAvailable && value.Version == requiredVersion &&
                value.RequiredVersion == requiredVersion && value.Platform == platform && HasTrustedSignature(value);
        }

        private static bool ValidShape(NativeUpdateManifest value)
        {
            return value != null && (value.Platform == "native" || value.Platform == "local") &&
                Regex.IsMatch(value.Version ?? "", @"\A[0-9]+(?:\.[0-9]+){1,3}\z") && value.RequiredVersion == value.Version &&
                value.FileName == "dead-signal-" + value.Platform + "-client-" + value.Version + ".zip" &&
                Regex.IsMatch(value.Sha256 ?? "", @"\A[0-9a-f]{64}\z") && value.Size > 0 && value.Size <= MaximumPackageBytes;
        }

        internal static byte[] SigningBytes(NativeUpdateManifest value)
        {
            return Encoding.UTF8.GetBytes("DeathHand client update v1\n" + value.Platform + "\n" + value.Version + "\n" +
                value.RequiredVersion + "\n" + value.FileName + "\n" + value.Size.ToString(CultureInfo.InvariantCulture) + "\n" + value.Sha256 + "\n");
        }

        internal static bool HasTrustedSignature(NativeUpdateManifest value)
        {
            if (!ValidShape(value) || value.SignatureAlgorithm != "rsa-sha256-v1" ||
                string.IsNullOrEmpty(value.Signature) || value.Signature.Length > 1024) return false;
            try
            {
                using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider(new CspParameters(24)))
                {
                    rsa.PersistKeyInCsp = false;
                    rsa.FromXmlString(PublisherPublicKey);
                    return rsa.VerifyData(SigningBytes(value), "SHA256", Convert.FromBase64String(value.Signature));
                }
            }
            catch (CryptographicException) { return false; }
            catch (FormatException) { return false; }
        }

        internal static void RunSelfTest()
        {
            NativeUpdateManifest value = new NativeUpdateManifest { Ok = true, UpdateAvailable = true, Version = "0.405",
                RequiredVersion = "0.405", Platform = "native", FileName = "dead-signal-native-client-0.405.zip",
                Sha256 = new string('a', 64), Size = 123, SignatureAlgorithm = "rsa-sha256-v1", Signature = "utl63tj3AkLSg6qV8sUAf0MqEhBdWS1PZUW5+bhcE2d6FgpMYd6OekDEfAZPymmJeO7Kw+hXhA5TTsiSL/IEWocMTpVPX2nrEi+oJQXb+snGA1FXrSNk1YdZHuZdRdfxzSGGxd/FqvEhHuelEzJEtqJqVpRaJ2pzRTGV1Hdg5qfDLvdlqjcgSpSTHpuHHBAym/OA6xV30JiMOdmXhHyObe+zLjiXQODLurKmj0nMFSrsiPmv/kff2g/C3GrNuC3gppV4fpS/FS/iAV/B9+0Jcp6Ba2UW3HVGwXDo/8GtazK6tZCOE/r72Xn0r8FmA9eX54jBB+5dXqsdVN8CLpmj6c2ABDDLGxqtha4gUGyYWhFXlWvKHWLzSR9ot6YWnYFLeEqIv+ZDOB0y4NUNdBaWWmUMdG3EukB9dXT+Lwo+UBis9Hl8EgODhzZ/kUso+54Ut+BVdMXfSlzgq3GMydotGyAMONvss59C18a+mX7X5UFSHcXie2w2JFRj22BNHl+N" };
            if (!ValidManifest(value, "0.405", "native") || ValidManifest(value, "0.405", "local") || ValidManifest(value, "0.406", "native"))
                throw new Exception("Publisher signature/version/edition guard failed.");
            ValidateDownload(value, "http://localhost:3000", "http://localhost:3000/update.zip");
            foreach (string url in new[] { "http://other-host:3000/update.zip", "http://localhost:3001/update.zip",
                "https://localhost:3000/update.zip", "file:///C:/update.zip", "http://user:secret@localhost:3000/update.zip" })
            {
                bool rejected = false;
                try { ValidateDownload(value, "http://localhost:3000", url); }
                catch (InvalidDataException) { rejected = true; }
                if (!rejected) throw new Exception("Unsafe update origin accepted.");
            }
            string signature = value.Signature;
            value.Signature = "";
            if (HasTrustedSignature(value)) throw new Exception("Unsigned update accepted.");
            value.Signature = "invalid";
            if (HasTrustedSignature(value)) throw new Exception("Malformed signature accepted.");
            value.Signature = signature; value.Size++;
            if (HasTrustedSignature(value)) throw new Exception("Changed package size accepted.");
            value.Size--; value.Sha256 = new string('b', 64);
            if (HasTrustedSignature(value)) throw new Exception("Changed package hash accepted.");
            value.Sha256 = new string('a', 64); value.Platform = "local"; value.FileName = "dead-signal-local-client-0.405.zip";
            if (HasTrustedSignature(value)) throw new Exception("Cross-edition signature replay accepted.");
            value.Platform = "native"; value.Version = value.RequiredVersion = "0.406"; value.FileName = "dead-signal-native-client-0.406.zip";
            if (HasTrustedSignature(value)) throw new Exception("Changed release identity accepted.");
            Console.WriteLine("Pinned publisher RSA-SHA256 signature, tamper/version/edition and same-origin policy PASS");
        }

        internal static void ValidateDownload(NativeUpdateManifest value, string server, string download)
        {
            Uri source, target;
            if (!HasTrustedSignature(value) || !Uri.TryCreate(server, UriKind.Absolute, out source) ||
                !Uri.TryCreate(download, UriKind.Absolute, out target) || source.Scheme != target.Scheme ||
                source.Host != target.Host || source.Port != target.Port || !string.IsNullOrEmpty(target.UserInfo) ||
                (target.Scheme != "http" && target.Scheme != "https"))
                throw new InvalidDataException("Unsigned, modified or cross-server update refused. Obtain an official build from the publisher.");
        }
    }
}
