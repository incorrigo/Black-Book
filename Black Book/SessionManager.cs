/////
/// INCORRIGO SYX DIGITAL COMMUNICATION SYSTEMS
/// h t t p s : / / i n c o r r i g o . i o /
////
/// Sessions At the Core of What We Do

using BlackBook.Security;
using BlackBook.Storage;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using System.Threading;

namespace BlackBook;

public static class SessionManager {
	public static string CurrentUserName { get; private set; } = string.Empty;
	public static BlackBookContainer? Data { get; private set; }
	private static byte[]? CurrentDataKey { get; set; }
	private static byte[]? _bookFingerprint;
	private static bool _needsReopen;
	private static volatile bool _applicationExiting;
	private static readonly SemaphoreSlim SessionGate = new(1, 1);
	// WPF can exit while an asynchronous unlock or rotation is returning its key.
	private static readonly object KeyLifetime = new();

	public static bool HasActiveSession => Data is not null;
	internal static bool IsBusy => SessionGate.CurrentCount == 0;

	private static void BeginOperation () {
		if (_applicationExiting)
			throw new InvalidOperationException("Black Book is closing.");
		if (!SessionGate.Wait(0))
			throw new InvalidOperationException("A profile operation is already in progress.");
	}

	/// <summary>True = password OK and data loaded.<br/>
	/// False = wrong password.<br/>
	/// Throws = tampering.</summary>
	public static async Task<bool> LoadSessionAsync (string user, string pw) {
		BeginOperation();
		try {
			user = ProfilePaths.ValidateProfileName(user);
			var unlocked = await SecureProfileManager.LoadUnlockedAsync(
				user, pw,
				ProfilePaths.UsersRoot);

			try {
				ClearSessionCore();
				lock (KeyLifetime) {
					if (_applicationExiting) throw new OperationCanceledException("Black Book is closing.");
					Data = unlocked.Data;
					ReplaceDataKey(unlocked.DataKey);
					CurrentUserName = user;
					_bookFingerprint = unlocked.BookFingerprint;
					_needsReopen = false;
				}
			} catch {
				CryptographicOperations.ZeroMemory(unlocked.DataKey);
				throw;
			}
			return true;
		}
		catch (ProfileAuthenticationException) { return false; }
		catch (FileNotFoundException ex) when (ex.FileName?.EndsWith("file.file") == true) {
			ClearSessionCore();

			// Clearly indicate the absence of the key file
			MessageBox.Show("This profile is locked because file.file is not present.\r\n\r\n" +
				"Replace file.file in the profile folder to unlock it.",
				"Black Book | Key Removed",
				MessageBoxButton.OK, MessageBoxImage.Warning);

			return false;
		} finally {
			SessionGate.Release();
		}
	}

	public static Task SaveCurrentProfileAsync (CancellationToken ct = default) =>
		SaveAsync(null, false, ct);

	public static Task SaveAndClearAsync () => SaveAsync(null, true, CancellationToken.None);

	internal static async Task ChangePasswordAsync (string currentPassword, string newPassword) {
		BeginOperation();
		try {
			if (Data is null || CurrentDataKey is null || _bookFingerprint is null)
				throw new InvalidOperationException("Open the profile before changing its password.");
			if (_needsReopen)
				throw new InvalidOperationException("Reopen the profile to verify the saved book before changing its password.");

			var rotated = await SecureProfileManager.RotatePasswordAsync(CurrentUserName, currentPassword,
				newPassword, ProfilePaths.UsersRoot, _bookFingerprint, CancellationToken.None);
			lock (KeyLifetime) {
				if (_applicationExiting) {
					CryptographicOperations.ZeroMemory(rotated.DataKey);
					return;
				}
				ReplaceDataKey(rotated.DataKey);
				_bookFingerprint = rotated.BookFingerprint;
			}
		} catch (ProfileStateException) {
			_needsReopen = true;
			throw;
		} finally {
			SessionGate.Release();
		}
	}

	internal static Task CommitChangeAsync (Action<BlackBookContainer> change) {
		ArgumentNullException.ThrowIfNull(change);
		return SaveAsync(change, false, CancellationToken.None);
	}

	private static async Task SaveAsync (Action<BlackBookContainer>? change, bool close, CancellationToken ct) {
		BeginOperation();
		try {
			if (Data is null && change is null) return;
			if (Data is null || CurrentDataKey is null || _bookFingerprint is null)
				throw new InvalidOperationException("Open a profile before saving.");
			if (_needsReopen)
				throw new InvalidOperationException("Reopen the profile to check the book on disk before saving again.");
			ct.ThrowIfCancellationRequested();
			using var draft = change is null ? null : new BookDraft(Data);
			if (draft is not null) change!(draft.Data);
			var fingerprint = await SecureProfileManager.WriteBookAsync(CurrentUserName, draft?.Data ?? Data,
				CurrentDataKey, ProfilePaths.UsersRoot, _bookFingerprint, ct);
			if (_applicationExiting) return;
			_bookFingerprint = fingerprint;
			if (draft is not null) {
				// If an observable collection subscriber fails, reload the already committed book.
				_needsReopen = true;
				draft.Publish();
				_needsReopen = false;
			}
			if (close) ClearSessionCore();
		} catch (ProfileStateException) {
			_needsReopen = true;
			throw;
		} finally {
			SessionGate.Release();
		}
	}

	public static void ClearSession () {
		BeginOperation();
		try {
			ClearSessionCore();
		} finally {
			SessionGate.Release();
		}
	}

	private static void ClearSessionCore () {
		BlackBookContainer? oldBook;
		lock (KeyLifetime) {
			oldBook = Data;
			Data = null;
			CurrentUserName = string.Empty;
			_bookFingerprint = null;
			_needsReopen = false;
			ClearCurrentDataKey();
		}
		// Collection listeners can run application code, including code that throws.
		oldBook?.Clear();
	}

	internal static void EndApplicationSession () {
		_applicationExiting = true;
		ClearSessionCore();
	}

	private static void ReplaceDataKey (byte[] dataKey) {
		ClearCurrentDataKey();
		CurrentDataKey = dataKey;
	}

	private static void ClearCurrentDataKey () {
		if (CurrentDataKey is null) return;

		CryptographicOperations.ZeroMemory(CurrentDataKey);
		CurrentDataKey = null;
	}
}
