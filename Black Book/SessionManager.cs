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
	public static BlackBook.Storage.BlackBookContainer? Data { get; private set; }
	private static byte[]? CurrentDataKey { get; set; }

	public static bool HasActiveSession => Data is not null;

	/// <summary>True = password OK and data loaded.<br/>
	/// False = wrong password.<br/>
	/// Throws = tampering.</summary>
	public static async Task<bool> LoadSessionAsync (string user, string pw) {
		try {
			user = ProfilePaths.ValidateProfileName(user);
			var unlocked = await SecureProfileManager.LoadUnlockedAsync(
				user, pw,
				ProfilePaths.UsersRoot);

			Data = unlocked.Data;
			ReplaceDataKey(unlocked.DataKey);
			CurrentUserName = user;
			return true;
		}
		catch (ProfileAuthenticationException) { return false; }
		catch (FileNotFoundException ex) when (ex.FileName?.EndsWith("file.file") == true) {
			ClearSession();

			// Clearly indicate the absence of the key file
			MessageBox.Show("This profile is locked because file.file is not present.\r\n\r\n" +
				"Replace file.file in the profile folder to unlock it.",
				"Black Book | Key Removed",
				MessageBoxButton.OK, MessageBoxImage.Warning);

			return false;
		}
	}

	public static async Task SaveCurrentProfileAsync (CancellationToken ct = default) {
		if (Data is null) return;           // nothing to do
		if (CurrentDataKey is null)
			throw new InvalidOperationException("No unlocked profile key is available for saving.");

		await SecureProfileManager.SaveProfileWithDataKeyAsync(
			CurrentUserName, Data, CurrentDataKey, ProfilePaths.UsersRoot, ct);
	}

	public static async Task SaveAndClearAsync () {
		await SaveCurrentProfileAsync();
		ClearSession();
	}

	public static void ClearSession () {
		Data?.Clear();
		Data = null;
		CurrentUserName = string.Empty;
		ClearCurrentDataKey();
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
