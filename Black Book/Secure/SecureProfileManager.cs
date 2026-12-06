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
using System;

namespace BlackBook.Security;

public static partial class SecureProfileManager {
	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool CreateDirectoryW (string path, IntPtr securityAttributes);

	private static string Dir (string root, string user) => ProfilePaths.GetProfileDirectory(root, user);
	private static string DataFile (string root, string u) => ProfilePaths.GetDataFile(root, u);
	private static string BundleFile (string root, string u) => ProfilePaths.GetBundleFile(root, u);

	public sealed record UnlockedProfile (BlackBookContainer Data, byte[] DataKey) {
		internal byte[] BookFingerprint { get; init; } = [];
	}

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
			var (wrappedBundle, dataKey) = CreateKeyMaterial(userName, password);
			byte[] wrappedData;
			try {
				wrappedData = EncryptBook(initialData, dataKey);
			} finally {
				CryptographicOperations.ZeroMemory(dataKey);
			}

			await WriteNewFileAsync(DataFile(usersRootDirectory, userName), wrappedData);
			await WriteNewFileAsync(BundleFile(usersRootDirectory, userName), wrappedBundle);
		}
		catch {
			foreach (var path in createdFiles)
				TryCleanup(() => File.Delete(path));
			TryCleanup(() => Directory.Delete(directory));
			throw;
		}

		async Task WriteNewFileAsync (string path, byte[] ciphertext) {
			ct.ThrowIfCancellationRequested();
			using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, useAsync: true);
			createdFiles.Add(path);
			await WriteVerifiedAsync(stream, ciphertext, SHA256.HashData(ciphertext));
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
		ct.ThrowIfCancellationRequested();
		byte[] bundle, book;
		// Read both files under overlapping handles so they belong to the same password change.
		using (var bundleStream = OpenExisting(BundleFile(root, user), FileAccess.Read, FileShare.Read))
		using (var bookStream = OpenExisting(DataFile(root, user), FileAccess.Read, FileShare.Read)) {
			bundle = await ReadBlobAsync(bundleStream, ct).ConfigureAwait(false);
			book = await ReadBlobAsync(bookStream, ct).ConfigureAwait(false);
		}

		var dataKey = UnwrapDataKey(user, pw, bundle);
		try {
			var json = DecryptBook(book, dataKey);
			try {
				var data = JsonSerializer.Deserialize<BlackBookContainer>(json) ?? new BlackBookContainer();
				return new UnlockedProfile(data, dataKey) { BookFingerprint = SHA256.HashData(book) };
			} finally {
				CryptographicOperations.ZeroMemory(json);
			}
		} catch {
			CryptographicOperations.ZeroMemory(dataKey);
			throw;
		}
	}

	public static async Task SaveProfileAsync (string user, string pw, BlackBookContainer data,
		string root, CancellationToken ct = default) {
		user = ProfilePaths.ValidateProfileName(user);
		using var bundle = OpenExisting(BundleFile(root, user), FileAccess.Read, FileShare.Read);
		var dataKey = UnwrapDataKey(user, pw, await ReadBlobAsync(bundle, ct).ConfigureAwait(false));
		try {
			await SaveProfileWithDataKeyAsync(user, data, dataKey, root, ct).ConfigureAwait(false);
		} finally {
			CryptographicOperations.ZeroMemory(dataKey);
		}
	}

	public static async Task SaveProfileWithDataKeyAsync (string user, BlackBookContainer data,
		byte[] dataKey, string root, CancellationToken ct = default) {
		await WriteBookAsync(user, data, dataKey, root, null, ct).ConfigureAwait(false);
	}

	internal static async Task<byte[]> WriteBookAsync (string user, BlackBookContainer data,
		byte[] dataKey, string root, byte[]? expectedFingerprint, CancellationToken ct) {
		ct.ThrowIfCancellationRequested();
		var path = DataFile(root, user);
		var wrapped = EncryptBook(data, dataKey);
		var fingerprint = SHA256.HashData(wrapped);
		bool writing = false;
		try {
			FileStream stream;
			bool isNew = false;
			try {
				stream = OpenExisting(path, FileAccess.ReadWrite, FileShare.None);
			} catch (FileNotFoundException) when (expectedFingerprint is null) {
				stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, useAsync: true);
				isNew = true;
			}
			using (stream) {
				if (expectedFingerprint is not null) {
					if (!await MatchesAsync(stream, expectedFingerprint, ct).ConfigureAwait(false))
						throw new ProfileStateException("The book on disk has changed since it was opened. Reopen the profile before saving again.");
				} else if (!isNew) {
					// The public key-only API has no expected fingerprint. Authenticate the current book first.
					var current = await ReadBlobAsync(stream, ct).ConfigureAwait(false);
					try {
						var plain = Crypto.AeadDecrypt(current, dataKey);
						CryptographicOperations.ZeroMemory(plain);
					} catch (Exception ex) when (ex is CryptographicException or InvalidDataException) {
						throw new ProfileStateException("The supplied key cannot open the current book. Reopen the profile before saving again.", ex);
					}
				}
				ct.ThrowIfCancellationRequested();
				writing = true;
				await WriteVerifiedAsync(stream, wrapped, fingerprint).ConfigureAwait(false);
			}
		} catch (Exception ex) when (writing && ex is IOException or UnauthorizedAccessException) {
			throw new ProfileStateException("The write was interrupted. Reopen the profile to verify the book before saving again.", ex);
		}
		return fingerprint;
	}

	private static FileStream OpenExisting (string path, FileAccess access, FileShare share) =>
		new(path, FileMode.Open, access, share, 4096, useAsync: true);

	private static async Task<byte[]> ReadBlobAsync (FileStream stream, CancellationToken ct) {
		stream.Position = 0;
		var bytes = new byte[checked((int)stream.Length)];
		await stream.ReadExactlyAsync(bytes, ct).ConfigureAwait(false);
		return bytes;
	}

	private static async Task<bool> MatchesAsync (FileStream stream, byte[] fingerprint, CancellationToken ct) {
		stream.Position = 0;
		var actual = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
		return CryptographicOperations.FixedTimeEquals(actual, fingerprint);
	}

	private static async Task WriteVerifiedAsync (FileStream stream, byte[] contents, byte[] fingerprint) {
		stream.Position = 0;
		await stream.WriteAsync(contents, CancellationToken.None).ConfigureAwait(false);
		stream.SetLength(contents.Length);
		stream.Flush(flushToDisk: true);
		if (!await MatchesAsync(stream, fingerprint, CancellationToken.None).ConfigureAwait(false))
			throw new IOException("The stored file did not match the bytes written.");
	}

	private static byte[] EncryptBook (BlackBookContainer data, byte[] dataKey) {
		var json = JsonSerializer.SerializeToUtf8Bytes(data);
		try {
			return Crypto.AeadEncrypt(json, dataKey);
		} finally {
			CryptographicOperations.ZeroMemory(json);
		}
	}

	private static byte[] DecryptBook (byte[] book, byte[] dataKey) {
		try {
			return Crypto.AeadDecrypt(book, dataKey);
		} catch (CryptographicException ex) {
			throw new ProfileDecryptionException("Profile data could not be authenticated.", ex);
		}
	}

	private static (byte[] Bundle, byte[] DataKey) CreateKeyMaterial (string user, string password) {
		using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP521);
		using var bundle = KeyBundle.FromEcdh(ecdh);
		var salt = Crypto.GenerateSalt();
		var json = JsonSerializer.SerializeToUtf8Bytes(bundle);
		try {
			var passwordKey = Crypto.DeriveAeadKey(user, password, salt);
			try {
				var encrypted = Crypto.AeadEncrypt(json, passwordKey.AsSpan(0, 32));
				var wrapped = new byte[salt.Length + encrypted.Length];
				salt.CopyTo(wrapped, 0);
				encrypted.CopyTo(wrapped, salt.Length);
				return (wrapped, DeriveDataKey(ecdh));
			} finally {
				CryptographicOperations.ZeroMemory(passwordKey);
			}
		} finally {
			CryptographicOperations.ZeroMemory(json);
		}
	}

	private static byte[] UnwrapDataKey (string user, string password, byte[] wrapped) {
		const int saltLength = 64;
		if (wrapped.Length < saltLength + 28)
			throw new InvalidDataException("Profile key bundle is too small.");
		var passwordKey = Crypto.DeriveAeadKey(user, password, wrapped[..saltLength]);
		byte[] json;
		try {
			json = Crypto.AeadDecrypt(wrapped.AsSpan(saltLength), passwordKey.AsSpan(0, 32));
		} catch (CryptographicException ex) {
			throw new ProfileAuthenticationException("Wrong password.", ex);
		} finally {
			CryptographicOperations.ZeroMemory(passwordKey);
		}
		try {
			using var bundle = JsonSerializer.Deserialize<KeyBundle>(json) ?? throw new InvalidDataException("Bundle JSON empty.");
			using var ecdh = bundle.ToEcdh();
			return DeriveDataKey(ecdh);
		} finally {
			CryptographicOperations.ZeroMemory(json);
		}
	}

	private static byte[] DeriveDataKey (ECDiffieHellman ecdh) {
		using var publicKey = ecdh.PublicKey;
		var secret = ecdh.DeriveKeyMaterial(publicKey);
		Span<byte> full = stackalloc byte[64];
		try {
			SHA512.HashData(secret, full);
			return full[..32].ToArray();
		} finally {
			CryptographicOperations.ZeroMemory(full);
			CryptographicOperations.ZeroMemory(secret);
		}
	}

	private sealed record KeyBundle (byte[] Qx, byte[] Qy, byte[] D) : IDisposable {
		public static KeyBundle FromEcdh (ECDiffieHellman ecdh) {
			var p = ecdh.ExportParameters(true);
			return new(p.Q.X!, p.Q.Y!, p.D!);
		}

		public ECDiffieHellman ToEcdh () => ECDiffieHellman.Create(new ECParameters {
			Curve = ECCurve.NamedCurves.nistP521,
			Q = new ECPoint { X = Qx, Y = Qy }, D = D
		});

		public void Dispose () {
			CryptographicOperations.ZeroMemory(Qx);
			CryptographicOperations.ZeroMemory(Qy);
			CryptographicOperations.ZeroMemory(D);
		}
	}
}
