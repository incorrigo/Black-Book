using BlackBook.Storage;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;

namespace BlackBook.Security;

public static partial class SecureProfileManager {
	public static async Task ChangePasswordAsync (string user, string currentPassword, string newPassword,
		string root, CancellationToken ct = default) {
		var rotated = await RotatePasswordAsync(user, currentPassword, newPassword, root, null, ct).ConfigureAwait(false);
		CryptographicOperations.ZeroMemory(rotated.DataKey);
	}

	internal static async Task<(byte[] DataKey, byte[] BookFingerprint)> RotatePasswordAsync (string user,
		string currentPassword, string newPassword, string root, byte[]? expectedFingerprint, CancellationToken ct) {
		user = ProfilePaths.ValidateProfileName(user);
		if (string.IsNullOrWhiteSpace(newPassword))
			throw new ArgumentException("Enter a new password.", nameof(newPassword));
		if (string.Equals(currentPassword, newPassword, StringComparison.Ordinal))
			throw new ArgumentException("Choose a password different from the current password.", nameof(newPassword));
		ct.ThrowIfCancellationRequested();
		byte[]? candidateKey = null;
		bool closingAfterWrite = false;
		try {
			byte[] fingerprint;
			IOException? restoredError = null;
			// All two-file operations acquire the companion first. Never create a missing profile file here.
			using (var bundle = OpenExisting(BundleFile(root, user), FileAccess.ReadWrite, FileShare.None))
			using (var book = OpenExisting(DataFile(root, user), FileAccess.ReadWrite, FileShare.None)) {
				var originalBundle = await ReadBlobAsync(bundle, ct).ConfigureAwait(false);
				var originalBook = await ReadBlobAsync(book, ct).ConfigureAwait(false);
				var originalFingerprint = SHA256.HashData(originalBook);
				if (expectedFingerprint is not null && !CryptographicOperations.FixedTimeEquals(originalFingerprint, expectedFingerprint))
					throw new ProfileStateException("The book on disk has changed. Reopen the profile before changing its password.");

				byte[] json;
				var previousKey = UnwrapDataKey(user, currentPassword, originalBundle);
				try {
					json = DecryptBook(originalBook, previousKey);
				} finally {
					CryptographicOperations.ZeroMemory(previousKey);
				}

				byte[] newBundle, newBook;
				try {
					ct.ThrowIfCancellationRequested();
					(newBundle, candidateKey) = CreateKeyMaterial(user, newPassword);
					// Preserve the exact authenticated JSON, including fields unknown to this version.
					newBook = Crypto.AeadEncrypt(json, candidateKey);
				} finally {
					CryptographicOperations.ZeroMemory(json);
				}

				fingerprint = SHA256.HashData(newBook);
				ct.ThrowIfCancellationRequested();
				closingAfterWrite = true;
				try {
					await WriteRotatedPairAsync(bundle, book, newBundle, newBook, fingerprint,
						originalBundle, originalBook, originalFingerprint).ConfigureAwait(false);
				} catch (IOException ex) when (ex is not ProfileStateException) {
					// Report a verified rollback only after both handles have closed successfully.
					restoredError = ex;
				}
			}

			closingAfterWrite = false;
			if (restoredError is not null) ExceptionDispatchInfo.Throw(restoredError);
			var result = (candidateKey!, fingerprint);
			candidateKey = null; // Ownership transfers to the caller after the handles are closed.
			return result;
		} catch (Exception ex) when (closingAfterWrite && ex is (IOException or UnauthorizedAccessException) and not ProfileStateException) {
			throw new ProfileStateException("The profile files could not be closed cleanly after the password change. Reopen the profile before saving again.", ex);
		} finally {
			CryptographicOperations.ZeroMemory(candidateKey);
		}
	}

	private static async Task WriteRotatedPairAsync (FileStream bundle, FileStream book, byte[] newBundle,
		byte[] newBook, byte[] newFingerprint, byte[] originalBundle, byte[] originalBook, byte[] originalFingerprint) {
		var newBundleFingerprint = SHA256.HashData(newBundle);
		var originalBundleFingerprint = SHA256.HashData(originalBundle);
		bool bookWriteStarted = false;
		try {
			// Make the new wrapped key durable before overwriting the only book.
			await WriteVerifiedAsync(bundle, newBundle, newBundleFingerprint).ConfigureAwait(false);
			bookWriteStarted = true;
			await WriteVerifiedAsync(book, newBook, newFingerprint).ConfigureAwait(false);
		} catch (Exception writeError) {
			// Both handles stay exclusive through rollback. A stopped process cannot perform this recovery.
			var errors = new List<Exception> { writeError };
			try {
				if (bookWriteStarted)
					await RestoreOriginalAsync(book, originalBook, originalFingerprint).ConfigureAwait(false);
				else if (!await MatchesAsync(book, originalFingerprint, CancellationToken.None).ConfigureAwait(false))
					throw new IOException("The original book could not be verified.");
			} catch (Exception bookError) {
				errors.Add(bookError);
				if (bookWriteStarted) {
					bool newPairIntact = false;
					try {
						newPairIntact = await MatchesAsync(book, newFingerprint, CancellationToken.None).ConfigureAwait(false)
							&& await MatchesAsync(bundle, newBundleFingerprint, CancellationToken.None).ConfigureAwait(false);
					} catch (Exception verificationError) {
						errors.Add(verificationError);
					}
					if (newPairIntact)
						throw new ProfileStateException("Both files match the new encryption key, but the password change could not be confirmed. Reopen the profile using the new password before saving again.", new AggregateException(errors));
				}
			}
			try {
				await RestoreOriginalAsync(bundle, originalBundle, originalBundleFingerprint).ConfigureAwait(false);
			} catch (Exception bundleError) {
				errors.Add(bundleError);
			}
			if (errors.Count > 1)
				throw new ProfileStateException("The password change was interrupted and the original pair could not be verified. Reopen the profile before saving again.", new AggregateException(errors));
			throw new IOException("The password change failed. Both original files were verified and the original password is still in effect.", writeError);
		}
	}

	private static async Task RestoreOriginalAsync (FileStream stream, byte[] original, byte[] fingerprint) {
		try {
			stream.Flush(flushToDisk: true);
			if (await MatchesAsync(stream, fingerprint, CancellationToken.None).ConfigureAwait(false)) return;
		} catch (IOException) {
			// A transient I/O error can also prevent this check. Try the saved ciphertext directly.
		}
		await WriteVerifiedAsync(stream, original, fingerprint).ConfigureAwait(false);
	}
}
