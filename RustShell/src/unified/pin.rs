//! Compatible with LiteProfilePin in the original Windows edition. Keep the
//! original salted verifier intact and delegate PBKDF2 to the Windows provider.
use std::ptr::{null, null_mut};
use windows_sys::Win32::Security::Cryptography::*;

#[derive(Clone, PartialEq, serde::Serialize, serde::Deserialize)]
#[serde(deny_unknown_fields)]
pub(super) struct Pin {
    salt: [u8; 16],
    expected: [u8; 32],
}
impl std::fmt::Debug for Pin {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.write_str("Locked")
    }
}
fn decode<const N: usize>(s: &str) -> Option<[u8; N]> {
    if s.len() != N.div_ceil(3) * 4
        || !s
            .bytes()
            .all(|b| b.is_ascii_alphanumeric() || b"+/=".contains(&b))
    {
        return None;
    }
    let mut result = [0u8; N];
    let mut size = N as u32;
    let ok = unsafe {
        CryptStringToBinaryA(
            s.as_ptr(),
            s.len() as u32,
            CRYPT_STRING_BASE64,
            result.as_mut_ptr(),
            &mut size,
            null_mut(),
            null_mut(),
        )
    };
    (ok != 0 && size == N as u32).then_some(result)
}
impl Pin {
    pub(super) fn verifier(&self) -> std::io::Result<(String, String)> {
        fn encode(bytes: &[u8]) -> std::io::Result<String> {
            let mut buf = [0u8; 48];
            let mut n = buf.len() as u32;
            let ok = unsafe {
                CryptBinaryToStringA(
                    bytes.as_ptr(),
                    bytes.len() as u32,
                    CRYPT_STRING_BASE64 | CRYPT_STRING_NOCRLF,
                    buf.as_mut_ptr(),
                    &mut n,
                )
            };
            if ok == 0 {
                return Err(std::io::Error::last_os_error());
            }
            String::from_utf8(buf[..n as usize].to_vec()).map_err(std::io::Error::other)
        }
        Ok((encode(&self.salt)?, encode(&self.expected)?))
    }
    pub fn parse(record: &str) -> Option<Self> {
        let (salt, key) = record.split_once(':')?;
        Some(Self {
            salt: decode(salt)?,
            expected: decode(key)?,
        })
    }
    pub fn create(digits: &[u8]) -> std::io::Result<Self> {
        let mut salt = [0u8; 16];
        if unsafe {
            BCryptGenRandom(
                null_mut(),
                salt.as_mut_ptr(),
                16,
                BCRYPT_USE_SYSTEM_PREFERRED_RNG,
            )
        } < 0
        {
            return Err(std::io::Error::other("Unable to create PIN"));
        }
        let expected = Self::derive(&salt, digits)
            .ok_or_else(|| std::io::Error::other("Cannot derive PIN"))?;
        Ok(Self { salt, expected })
    }
    fn derive(salt: &[u8; 16], digits: &[u8]) -> Option<[u8; 32]> {
        if !(4..=8).contains(&digits.len()) || !digits.iter().all(u8::is_ascii_digit) {
            return None;
        }
        let mut alg = Default::default();
        let mut key = [0u8; 32];
        let status = unsafe {
            if BCryptOpenAlgorithmProvider(
                &mut alg,
                BCRYPT_SHA256_ALGORITHM,
                null(),
                BCRYPT_ALG_HANDLE_HMAC_FLAG,
            ) < 0
            {
                return None;
            }
            let status = BCryptDeriveKeyPBKDF2(
                alg,
                digits.as_ptr(),
                digits.len() as u32,
                salt.as_ptr(),
                16,
                120000,
                key.as_mut_ptr(),
                32,
                0,
            );
            BCryptCloseAlgorithmProvider(alg, 0);
            status
        };
        (status >= 0).then_some(key)
    }
    pub fn verify(&self, digits: &[u8]) -> bool {
        let Some(key) = Self::derive(&self.salt, digits) else {
            return false;
        };
        key.iter()
            .zip(self.expected)
            .fold(0u8, |diff, (a, b)| diff | (a ^ b))
            == 0
    }
}
