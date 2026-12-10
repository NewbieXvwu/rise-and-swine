using System.IO;
using System.Security.Cryptography;

namespace RiseAndSwine.Saves
{
	/// <summary>Encrypts and decrypts the save files with AES, from a key and salt derived the way the original game did, so the original saves still open.</summary>
	public class CryptoUtility
	{
		// The original save format's key derivation: PBKDF2-SHA1 with 1000
		// iterations, giving an AES-256 key and a 128-bit IV.
		private const int KeyIterations = 1000;

		private const int KeyBytes = 32;

		private const int IvBytes = 16;

		public CryptoUtility(string key)
		{
			byte[] salt = new byte[]
			{
				82,
				166,
				66,
				87,
				146,
				51,
				179,
				108,
				242,
				110,
				98,
				237,
				124
			};
			// The explicit 1000 iterations and SHA1 match the defaults the old
			// two-argument constructor used, so the derived key and IV stay the same.
			using (Rfc2898DeriveBytes keyDerivation = new Rfc2898DeriveBytes(key, salt, KeyIterations, HashAlgorithmName.SHA1))
			{
				m_keyBytes = keyDerivation.GetBytes(KeyBytes);
				m_ivBytes = keyDerivation.GetBytes(IvBytes);
			}
		}

		public byte[] Encrypt(byte[] clearTextBytes)
		{
			byte[] encryptedBytes;
			using (Aes aes = Aes.Create())
			{
				aes.Key = m_keyBytes;
				aes.IV = m_ivBytes;
				using (MemoryStream memoryStream = new MemoryStream())
				{
					using (CryptoStream cryptoStream = new CryptoStream(memoryStream, aes.CreateEncryptor(), CryptoStreamMode.Write))
					{
						cryptoStream.Write(clearTextBytes, 0, clearTextBytes.Length);
						cryptoStream.FlushFinalBlock();
						memoryStream.Position = 0L;
						byte[] cipherBytes = new byte[memoryStream.Length];
						memoryStream.Read(cipherBytes, 0, cipherBytes.Length);
						encryptedBytes = cipherBytes;
					}
				}
			}
			return encryptedBytes;
		}

		public byte[] Decrypt(byte[] encryptedBytes, int offset)
		{
			byte[] decryptedBytes;
			using (Aes aes = Aes.Create())
			{
				aes.Key = m_keyBytes;
				aes.IV = m_ivBytes;
				using (MemoryStream memoryStream = new MemoryStream())
				{
					using (CryptoStream cryptoStream = new CryptoStream(memoryStream, aes.CreateDecryptor(), CryptoStreamMode.Write))
					{
						cryptoStream.Write(encryptedBytes, offset, encryptedBytes.Length - offset);
						cryptoStream.FlushFinalBlock();
						memoryStream.Position = 0L;
						byte[] plainBytes = new byte[memoryStream.Length];
						memoryStream.Read(plainBytes, 0, plainBytes.Length);
						decryptedBytes = plainBytes;
					}
				}
			}
			return decryptedBytes;
		}

		public static byte[] ComputeHash(byte[] data)
		{
			using (SHA1 sha1 = SHA1.Create())
			{
				return sha1.ComputeHash(data);
			}
		}

		public byte[] ComputeHash(byte[] data, int offset, int count)
		{
			using (SHA1 sha1 = SHA1.Create())
			{
				return sha1.ComputeHash(data, offset, count);
			}
		}

		private byte[] m_keyBytes;

		private byte[] m_ivBytes;
	}
}
