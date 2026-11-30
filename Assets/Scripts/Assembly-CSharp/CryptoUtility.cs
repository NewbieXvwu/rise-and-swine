using System.IO;
using System.Security.Cryptography;

public class CryptoUtility
{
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
		using (Rfc2898DeriveBytes rfc2898DeriveBytes = new Rfc2898DeriveBytes(key, salt, 1000, HashAlgorithmName.SHA1))
		{
			this.m_keyBytes = rfc2898DeriveBytes.GetBytes(32);
			this.m_ivBytes = rfc2898DeriveBytes.GetBytes(16);
		}
	}

	public byte[] Encrypt(byte[] clearTextBytes)
	{
		byte[] result;
		using (Aes aes = Aes.Create())
		{
			aes.Key = this.m_keyBytes;
			aes.IV = this.m_ivBytes;
			using (MemoryStream memoryStream = new MemoryStream())
			{
				using (CryptoStream cryptoStream = new CryptoStream(memoryStream, aes.CreateEncryptor(), CryptoStreamMode.Write))
				{
					cryptoStream.Write(clearTextBytes, 0, clearTextBytes.Length);
					cryptoStream.FlushFinalBlock();
					memoryStream.Position = 0L;
					byte[] array = new byte[memoryStream.Length];
					memoryStream.Read(array, 0, array.Length);
					result = array;
				}
			}
		}
		return result;
	}

	public byte[] Decrypt(byte[] encryptedBytes, int offset)
	{
		byte[] result;
		using (Aes aes = Aes.Create())
		{
			aes.Key = this.m_keyBytes;
			aes.IV = this.m_ivBytes;
			using (MemoryStream memoryStream = new MemoryStream())
			{
				using (CryptoStream cryptoStream = new CryptoStream(memoryStream, aes.CreateDecryptor(), CryptoStreamMode.Write))
				{
					cryptoStream.Write(encryptedBytes, offset, encryptedBytes.Length - offset);
					cryptoStream.FlushFinalBlock();
					memoryStream.Position = 0L;
					byte[] array = new byte[memoryStream.Length];
					memoryStream.Read(array, 0, array.Length);
					result = array;
				}
			}
		}
		return result;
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
