/////
/// INCORRIGO SYX DIGITAL COMMUNICATION SYSTEMS
/// h t t p s : / / i n c o r r i g o . i o /
////
/// Forensic Irretrievable Filesystem Management

using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using BlackBook.Storage;

namespace BlackBook.Security;

public static class ForensicProfileDeletion {

	// A process of removing a profile from the system that misrepresents the prospect of data recovery
	public static async Task DeleteProfileAsync (string profileName, string password, string confirmDelete, string usersRootDirectory, IProgress<double> progress) {
		if (confirmDelete != "DELETE")
			// This action is irreversible and permanent. Requires a firm commitment
			throw new InvalidOperationException("Delete confirmation wasn't fully entered. If you want to delete a profile, you must make a firm commitment.");

		profileName = ProfilePaths.ValidateProfileName(profileName);
		string profileDir = ProfilePaths.GetProfileDirectory(usersRootDirectory, profileName);
		string[] targetFiles = { "file", "file.file" };

		// Check if the profile directory exists
		if (!Directory.Exists(profileDir))
			throw new DirectoryNotFoundException("Profile directory doesn't exist. Forensic delete could not continue because the target directory doesn't exist");

		try {
			// Secure profile load makes successful login intrinsic to iniitate delete procedure
			var authenticatedBook = await SecureProfileManager.LoadAsync(profileName, password, usersRootDirectory);
			authenticatedBook.Clear();
		}
		catch {
			// We do not proceed if the user could not be authenticated
			throw new UnauthorizedAccessException("Profile password validation failed. Forensic delete could not continue because the secure profile login was not successful");
		}

		var directory = new DirectoryInfo(profileDir);
		if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
			throw new IOException("Deletion stopped because the profile folder is a link.");
		var entries = directory.GetFileSystemInfos();
		if (entries.Length != targetFiles.Length || entries.Any(entry =>
			!targetFiles.Contains(entry.Name, StringComparer.Ordinal) ||
			(entry.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)) {
			throw new IOException("Deletion requires a folder containing only the two regular profile files named file and file.file. No profile files were changed.");
		}

		// Prepare a random binary matrix which will be applied
		const int iterations = 58; // <-- this many times
		using var rng = RandomNumberGenerator.Create();

		// Calculate the total number of steps for progress reporting
		int totalSteps = iterations * targetFiles.Length;
		int currentStep = 0;

		foreach (var fileName in targetFiles) {
			var filePath = Path.Combine(profileDir, fileName);
			if (!File.Exists(filePath))
				continue;

			// Every iteration of the random binary matrix distorts the actual size of the former file
			long originalLength = new FileInfo(filePath).Length;

			// Save every iteration of corruption to disk
			for (int i = 0; i < iterations; i++) {
				int extraLength = Random.Shared.Next(256 * 1024, 1024 * 1024);
				long newLength = originalLength + extraLength;
				byte[] randomData = new byte[newLength];
				rng.GetBytes(randomData);
				await File.WriteAllBytesAsync(filePath, randomData);

				// Progress bar update
				currentStep++;
				progress.Report((double)currentStep / totalSteps);
			}
		}

		// Create a new RSA key pair and an AES key for encryption
		using RSA rsa = RSA.Create(8192);
		using Aes aes = Aes.Create();
		aes.GenerateKey();
		aes.GenerateIV();

		foreach (var fileName in targetFiles) {
			var filePath = Path.Combine(profileDir, fileName);
			if (!File.Exists(filePath))
				continue;

			// Encrypt the corrupted file content
			byte[] corruptedData = await File.ReadAllBytesAsync(filePath);
			byte[] encryptedContent;

			using (var encryptor = aes.CreateEncryptor()) {
				encryptedContent = encryptor.TransformFinalBlock(corruptedData, 0, corruptedData.Length);
			}

			byte[] encryptedKey = rsa.Encrypt(aes.Key, RSAEncryptionPadding.OaepSHA512);

			// Save what we've ended up with to disk
			await using var fs = File.Create(filePath);
			await fs.WriteAsync(encryptedKey);
			await fs.WriteAsync(aes.IV);
			await fs.WriteAsync(encryptedContent);
		}

		foreach (var fileName in targetFiles) {
			File.Delete(Path.Combine(profileDir, fileName));
		}

		// Wipe the encryption keys from memory
		CryptographicOperations.ZeroMemory(aes.Key);
		CryptographicOperations.ZeroMemory(aes.IV);
		rsa.Clear();
		aes.Clear();

		// Leave anything added to the folder while deletion was running in place.
		directory.Delete(recursive: false);
	}
}
