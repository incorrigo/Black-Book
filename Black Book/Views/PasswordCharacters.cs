using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Controls;

namespace BlackBook.Views;

// Short-lived, clearable characters for form validation; PasswordBox.Password creates an immutable string.
internal sealed class PasswordCharacters : IDisposable {
	private readonly char[] _characters;
	public ReadOnlySpan<char> Value => _characters;

	public PasswordCharacters (PasswordBox box) {
		using var secret = box.SecurePassword;
		_characters = new char[secret.Length];
		if (_characters.Length == 0) return;
		var value = Marshal.SecureStringToBSTR(secret);
		try {
			Marshal.Copy(value, _characters, 0, _characters.Length);
		}
		catch {
			Dispose();
			throw;
		}
		finally {
			Marshal.ZeroFreeBSTR(value);
		}
	}

	public static bool Matches (PasswordBox box, string value) {
		using var characters = new PasswordCharacters(box);
		return characters.Value.SequenceEqual(value.AsSpan());
	}

	public PasswordStrength Strength () {
		bool upper = false, digit = false, symbol = false;
		foreach (var c in _characters) {
			upper |= char.IsUpper(c);
			digit |= char.IsDigit(c);
			symbol |= !char.IsLetterOrDigit(c);
		}
		if (_characters.Length >= 12 && upper && digit && symbol) return PasswordStrength.Strong;
		if (_characters.Length >= 8 && (upper || digit)) return PasswordStrength.Medium;
		return _characters.Length >= 4 ? PasswordStrength.Weak : PasswordStrength.None;
	}

	public void Dispose () => CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(_characters.AsSpan()));
}

internal enum PasswordStrength { None, Weak, Medium, Strong }
