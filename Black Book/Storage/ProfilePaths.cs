using System;
using System.IO;
using System.Linq;

namespace BlackBook.Storage;

public static class ProfilePaths {
	private static readonly string[] ReservedDeviceNames = {
		"CON", "PRN", "AUX", "NUL",
		"COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
		"LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
	};

	public static string UsersRoot =>
		Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Users");

	public static string ValidateProfileName (string profileName) {
		if (profileName is null)
			throw new ArgumentNullException(nameof(profileName));

		var name = profileName.Trim();

		if (string.IsNullOrWhiteSpace(name))
			throw new ArgumentException("Profile name cannot be empty.", nameof(profileName));

		if (name is "." or "..")
			throw new ArgumentException("Profile name cannot be a relative path segment.", nameof(profileName));

		if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
			name.Contains(Path.DirectorySeparatorChar) ||
			name.Contains(Path.AltDirectorySeparatorChar))
			throw new ArgumentException("Profile name cannot contain path separators or invalid filename characters.", nameof(profileName));

		if (name.EndsWith('.') || name.EndsWith(' '))
			throw new ArgumentException("Profile name cannot end with a dot or space.", nameof(profileName));

		var deviceName = name.Split('.')[0];
		if (ReservedDeviceNames.Contains(deviceName, StringComparer.OrdinalIgnoreCase))
			throw new ArgumentException("Profile name uses a reserved Windows device name.", nameof(profileName));

		return name;
	}

	public static string GetProfileDirectory (string usersRootDirectory, string profileName) {
		var root = GetCanonicalRoot(usersRootDirectory);
		var name = ValidateProfileName(profileName);
		var directory = Path.GetFullPath(Path.Combine(root, name));

		if (!IsChildPath(root, directory))
			throw new ArgumentException("Profile path must stay inside the Users directory.", nameof(profileName));

		return directory;
	}

	public static string GetDataFile (string usersRootDirectory, string profileName) =>
		Path.Combine(GetProfileDirectory(usersRootDirectory, profileName), "file");

	public static string GetBundleFile (string usersRootDirectory, string profileName) =>
		Path.Combine(GetProfileDirectory(usersRootDirectory, profileName), "file.file");

	private static string GetCanonicalRoot (string usersRootDirectory) {
		if (string.IsNullOrWhiteSpace(usersRootDirectory))
			throw new ArgumentException("Users root directory cannot be empty.", nameof(usersRootDirectory));

		return Path.GetFullPath(usersRootDirectory);
	}

	private static bool IsChildPath (string root, string path) {
		var normalizedRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
		var normalizedPath = Path.GetFullPath(path);
		return normalizedPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
	}
}
