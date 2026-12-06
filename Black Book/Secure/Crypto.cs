/////
/// INCORRIGO SYX DIGITAL COMMUNICATION SYSTEMS
/// h t t p s : / / i n c o r r i g o . i o /
////
/// Sovereign Cryptographic Solutions

using Konscious.Security.Cryptography;
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace BlackBook.Security;

internal static class Crypto {
	public static byte[] DeriveAeadKey (string user, string password, byte[] salt) {
		// The prefix, two spaces and Argon2 output length are part of the profile format.
		ReadOnlySpan<byte> prefix = "BB 1 / "u8;
		var userBytes = Encoding.UTF8.GetByteCount(user.AsSpan());
		var passwordBytes = Encoding.UTF8.GetByteCount(password.AsSpan());
		var composite = new byte[checked(prefix.Length + userBytes + 2 + passwordBytes)];
		try {
			prefix.CopyTo(composite);
			Encoding.UTF8.GetBytes(user.AsSpan(), composite.AsSpan(prefix.Length));
			var separator = prefix.Length + userBytes;
			"  "u8.CopyTo(composite.AsSpan(separator));
			Encoding.UTF8.GetBytes(password.AsSpan(), composite.AsSpan(separator + 2));
			using var argon2 = new Argon2id(composite) {
				Salt = salt,
				DegreeOfParallelism = 7,
				MemorySize = 524288,
				Iterations = 8
			};
			return argon2.GetBytes(512);
		}
		finally {
			CryptographicOperations.ZeroMemory(composite);
		}
	}

	public static byte[] GenerateSalt (int length = 64) => RandomNumberGenerator.GetBytes(length);

	// AEAD encryption using ChaCha20-Poly1305
	public static byte[] AeadEncrypt (ReadOnlySpan<byte> plain, ReadOnlySpan<byte> key) {
		var blob = new byte[12 + 16 + plain.Length];
		RandomNumberGenerator.Fill(blob.AsSpan(0, 12));
		using var aead = new ChaCha20Poly1305(key);
		aead.Encrypt(blob.AsSpan(0, 12), plain, blob.AsSpan(28), blob.AsSpan(12, 16), null);
		return blob;
	}

	public static byte[] AeadDecrypt (ReadOnlySpan<byte> blob, ReadOnlySpan<byte> key) {
		if (blob.Length < 28) throw new InvalidDataException("AEAD blob too small.");
		var plain = new byte[blob.Length - 28];
		using var aead = new ChaCha20Poly1305(key);
		try {
			aead.Decrypt(blob[..12], blob[28..], blob.Slice(12, 16), plain, null);
			return plain;
		}
		catch {
			CryptographicOperations.ZeroMemory(plain);
			throw;
		}
	}
}
