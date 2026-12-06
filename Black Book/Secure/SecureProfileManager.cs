/////
/// INCORRIGO SYX DIGITAL COMMUNICATION SYSTEMS
/// h t t p s : / / i n c o r r i g o . i o /
////
/// Secure Profile Manager


using BlackBook.Storage;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using System.Linq;
using System;

namespace BlackBook.Security;

public static class SecureProfileManager {
	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool CreateDirectoryW (string path, IntPtr securityAttributes);

	private static string Dir (string root, string user) => ProfilePaths.GetProfileDirectory(root, user);
	private static string DataFile (string root, string u) => ProfilePaths.GetDataFile(root, u);
	private static string BundleFile (string root, string u) => ProfilePaths.GetBundleFile(root, u);

	public sealed record UnlockedProfile (BlackBookContainer Data, byte[] DataKey);

	public static async Task CreateProfileAsync (string userName, string password,
		BlackBookContainer initialData,
		string usersRootDirectory,
		CancellationToken ct = default) {
		userName = ProfilePaths.ValidateProfileName(userName);
		var directory = Dir(usersRootDirectory, userName);
		var createdFiles = new List<string>(2);
		ct.ThrowIfCancellationRequested();
		Directory.CreateDirectory(usersRootDirectory);

		// Claim the name in one filesystem operation, including when another instance is creating it.
		if (!CreateDirectoryW(directory, IntPtr.Zero)) {
			var error = Marshal.GetLastPInvokeError();
			const int errorFileExists = 80, errorAlreadyExists = 183;
			if (error is errorFileExists or errorAlreadyExists)
				throw new ProfileAlreadyExistsException();
			throw new Win32Exception(error);
		}

		try {
			using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP521);
			var salt = Crypto.GenerateSalt();
			var bundleJson = JsonSerializer.SerializeToUtf8Bytes(KeyBundle.FromEcdh(ecdh));
			var fullPwKey = Crypto.DeriveAeadKey(userName, password, salt);
			var pwKey = fullPwKey[..32];
			byte[] wrappedBundle;
			try {
				wrappedBundle = Crypto.AeadEncrypt(bundleJson, pwKey);
			}
			finally {
				CryptographicOperations.ZeroMemory(bundleJson);
				CryptographicOperations.ZeroMemory(fullPwKey);
				CryptographicOperations.ZeroMemory(pwKey);
			}

			var initJson = JsonSerializer.SerializeToUtf8Bytes(initialData);
			var dataKey = DeriveDataKey(ecdh);
			byte[] wrappedData;
			try {
				wrappedData = Crypto.AeadEncrypt(initJson, dataKey);
			}
			finally {
				CryptographicOperations.ZeroMemory(initJson);
				CryptographicOperations.ZeroMemory(dataKey);
			}

			await WriteNewFileAsync(DataFile(usersRootDirectory, userName), wrappedData);
			await WriteNewFileAsync(BundleFile(usersRootDirectory, userName), salt.Concat(wrappedBundle).ToArray());
		}
		catch {
			foreach (var path in createdFiles)
				TryCleanup(() => File.Delete(path));
			TryCleanup(() => Directory.Delete(directory));
			throw;
		}

		async Task WriteNewFileAsync (string path, byte[] ciphertext) {
			using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true);
			createdFiles.Add(path);
			await stream.WriteAsync(ciphertext, ct);
		}

		static void TryCleanup (Action cleanup) {
			try {
				cleanup();
			}
			catch (IOException) { }
			catch (UnauthorizedAccessException) { }
		}
	}

	public static async Task<BlackBookContainer> LoadAsync (string user, string pw,
		string root, CancellationToken ct = default) {
		var unlocked = await LoadUnlockedAsync(user, pw, root, ct);
		CryptographicOperations.ZeroMemory(unlocked.DataKey);
		return unlocked.Data;
	}

	public static async Task<UnlockedProfile> LoadUnlockedAsync (string user, string pw,
		string root, CancellationToken ct = default) {
		user = ProfilePaths.ValidateProfileName(user);
		var combinedBlob = await File.ReadAllBytesAsync(BundleFile(root, user), ct);
		if (combinedBlob.Length < 64)
			throw new InvalidDataException("Profile key bundle is too small.");

		var salt = combinedBlob[..64]; // Explicitly 64-byte salt
		var encryptedBlob = combinedBlob[64..];

		// 32-byte key for ChaCha20-Poly1305
		var fullPwKey = Crypto.DeriveAeadKey(user, pw, salt);
		var pwKey = fullPwKey.Take(32).ToArray();


		KeyBundle bundle;

		try {
			var plain = Crypto.AeadDecrypt(encryptedBlob, pwKey);
			bundle = JsonSerializer.Deserialize<KeyBundle>(plain)
				?? throw new InvalidDataException("Bundle JSON empty");
		}
		catch (CryptographicException ex) {
			throw new ProfileAuthenticationException("Wrong password.", ex);
		}
		finally {
			CryptographicOperations.ZeroMemory(fullPwKey);
			CryptographicOperations.ZeroMemory(pwKey);
		}

		using var ecdh = bundle.ToEcdh();
		var dataKey = DeriveDataKey(ecdh);
		var wrapped = await File.ReadAllBytesAsync(DataFile(root, user), ct);

		byte[] json;
		try {
			json = Crypto.AeadDecrypt(wrapped, dataKey);
		}
		catch (CryptographicException ex) {
			throw new ProfileDecryptionException("Profile data tampered.", ex);
		}

		var data = JsonSerializer.Deserialize<BlackBookContainer>(json)
			?? new BlackBookContainer();
		CryptographicOperations.ZeroMemory(json);

		return new UnlockedProfile(data, dataKey);
	}

	public static async Task SaveProfileAsync (string user, string pw, BlackBookContainer data,
		string root, CancellationToken ct = default) {
		user = ProfilePaths.ValidateProfileName(user);
		var bundleBlob = await File.ReadAllBytesAsync(BundleFile(root, user), ct);
		if (bundleBlob.Length < 64)
			throw new InvalidDataException("Profile key bundle is too small.");

		var salt = bundleBlob[..64]; // Salt the fucking earth

		// ChaCha20-Poly1305
		var fullPwKey = Crypto.DeriveAeadKey(user, pw, salt);
		var pwKey = fullPwKey.Take(32).ToArray();

		var bundle = JsonSerializer.Deserialize<KeyBundle>(
			Crypto.AeadDecrypt(bundleBlob[64..], pwKey));

		using var ecdh = bundle!.ToEcdh();
		var dataKey = DeriveDataKey(ecdh);
		await SaveProfileWithDataKeyAsync(user, data, dataKey, root, ct);

		CryptographicOperations.ZeroMemory(fullPwKey);
		CryptographicOperations.ZeroMemory(pwKey);
		CryptographicOperations.ZeroMemory(dataKey);
	}

	public static async Task SaveProfileWithDataKeyAsync (string user, BlackBookContainer data,
		byte[] dataKey, string root,
		CancellationToken ct = default) {
		user = ProfilePaths.ValidateProfileName(user);
		var json = JsonSerializer.SerializeToUtf8Bytes(data);
		var wrapped = Crypto.AeadEncrypt(json, dataKey);

		await File.WriteAllBytesAsync(DataFile(root, user), wrapped, ct);

		CryptographicOperations.ZeroMemory(json);
	}

	public static async Task ChangePasswordAsync (string user, string currentPassword, string newPassword,
		string root, CancellationToken ct = default) {
		user = ProfilePaths.ValidateProfileName(user);
		var bundlePath = BundleFile(root, user);
		var bundleBlob = await File.ReadAllBytesAsync(bundlePath, ct);
		if (bundleBlob.Length < 64)
			throw new InvalidDataException("Profile key bundle is too small.");

		var salt = bundleBlob[..64];
		var encryptedBundle = bundleBlob[64..];
		var oldFullKey = Crypto.DeriveAeadKey(user, currentPassword, salt);
		var oldKey = oldFullKey.Take(32).ToArray();
		byte[] bundlePlain;

		try {
			bundlePlain = Crypto.AeadDecrypt(encryptedBundle, oldKey);
		}
		catch (CryptographicException ex) {
			throw new ProfileAuthenticationException("Wrong password.", ex);
		}
		finally {
			CryptographicOperations.ZeroMemory(oldFullKey);
			CryptographicOperations.ZeroMemory(oldKey);
		}

		var newSalt = Crypto.GenerateSalt();
		var newFullKey = Crypto.DeriveAeadKey(user, newPassword, newSalt);
		var newKey = newFullKey.Take(32).ToArray();
		var newWrapped = Crypto.AeadEncrypt(bundlePlain, newKey);
		var finalBlob = newSalt.Concat(newWrapped).ToArray();
		await File.WriteAllBytesAsync(bundlePath, finalBlob, ct);

		CryptographicOperations.ZeroMemory(bundlePlain);
		CryptographicOperations.ZeroMemory(newFullKey);
		CryptographicOperations.ZeroMemory(newKey);
	}


	private static byte[] DeriveDataKey (ECDiffieHellman ecdh) {
		var secret = ecdh.DeriveKeyMaterial(ecdh.PublicKey);
		using var sha = SHA512.Create();
		var full = sha.ComputeHash(secret);
		var key = new byte[32];
		Buffer.BlockCopy(full, 0, key, 0, 32);
		CryptographicOperations.ZeroMemory(full);
		CryptographicOperations.ZeroMemory(secret);
		return key;
	}

	internal record KeyBundle (string Qx, string Qy, string D) {
		public static KeyBundle FromEcdh (ECDiffieHellman ecdh) {
			var p = ecdh.ExportParameters(true);
			return new(
				Convert.ToBase64String(p.Q.X),
				Convert.ToBase64String(p.Q.Y),
				Convert.ToBase64String(p.D));
		}

		public ECDiffieHellman ToEcdh () {
			var p = new ECParameters {
				Curve = ECCurve.NamedCurves.nistP521,
				Q = new ECPoint {
					X = Convert.FromBase64String(Qx),
					Y = Convert.FromBase64String(Qy)
				},
				D = Convert.FromBase64String(D)
			};
			var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP521);
			ecdh.ImportParameters(p);
			return ecdh;
		}
	}
}
