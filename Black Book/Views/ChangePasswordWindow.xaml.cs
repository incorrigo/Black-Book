/////
/// INCORRIGO SYX DIGITAL COMMUNICATION SYSTEMS
/// h t t p s : / / i n c o r r i g o . i o /
////
/// Password Management Implementation


using System;
using System.Windows;
using System.Windows.Media;
using BlackBook.Security;

namespace BlackBook.Views;

public partial class ChangePasswordWindow : Window {
	public ChangePasswordWindow () {
		InitializeComponent();
		ChangeButton.IsEnabled = false;
		Closed += (_, _) => {
			CurrentPasswordBox.PasswordChanged -= PasswordChanged;
			NewPasswordBox.PasswordChanged -= PasswordChanged;
			ConfirmPasswordBox.PasswordChanged -= PasswordChanged;
			CurrentPasswordBox.Clear();
			NewPasswordBox.Clear();
			ConfirmPasswordBox.Clear();
		};
	}

	private void PasswordChanged (object sender, RoutedEventArgs e) {
		using var current = new PasswordCharacters(CurrentPasswordBox);
		using var password = new PasswordCharacters(NewPasswordBox);
		using var confirm = new PasswordCharacters(ConfirmPasswordBox);
		PasswordStrengthIndicator.Fill = password.Strength() switch {
			PasswordStrength.Weak => new SolidColorBrush(Color.FromRgb(120, 40, 40)),   // dark red
			PasswordStrength.Medium => new SolidColorBrush(Color.FromRgb(128, 0, 128)),   // purple
			PasswordStrength.Strong => new SolidColorBrush(Color.FromRgb(0, 128, 0)),     // green
			_ => new SolidColorBrush(Color.FromRgb(128, 128, 128))  // gray
		};
		bool matches = !password.Value.IsEmpty && password.Value.SequenceEqual(confirm.Value);
		ConfirmPasswordBox.BorderBrush = matches
			? new SolidColorBrush(Color.FromRgb(0, 200, 0))       // green border if match
			: new SolidColorBrush(Color.FromRgb(171, 173, 179));  // default light gray border
		ChangeButton.IsEnabled = !current.Value.IsWhiteSpace() && !password.Value.IsWhiteSpace() && matches;
	}

	private async void Change_Click (object sender, RoutedEventArgs e) {
		string currentPw = CurrentPasswordBox.Password;
		string newPw = NewPasswordBox.Password;

		if (string.IsNullOrWhiteSpace(currentPw) || string.IsNullOrWhiteSpace(newPw)) {
			MessageBox.Show("You need to enter all the details", "Change Password",
				MessageBoxButton.OK, MessageBoxImage.Warning);
			return;
		}
		if (!PasswordCharacters.Matches(ConfirmPasswordBox, newPw)) {
			MessageBox.Show("Both of the new passwords must match", "Confirm Password",
				MessageBoxButton.OK, MessageBoxImage.Error);
			return;
		}
		if (string.Equals(currentPw, newPw, StringComparison.Ordinal)) {
			MessageBox.Show("Choose a password different from your current password.", "Change Password",
				MessageBoxButton.OK, MessageBoxImage.Warning);
			return;
		}

		try {
			using var submission = PendingSubmission.TryBegin(this);
			if (submission is null) return;
			await SessionManager.ChangePasswordAsync(currentPw, newPw);
		}
		catch (ProfileAuthenticationException) {
			MessageBox.Show("The current password you entered is incorrect", "Change Password",
				MessageBoxButton.OK, MessageBoxImage.None);
			return;
		}
		catch (Exception ex) {
			MessageBox.Show($"Failed to change password:\n{ex.Message}", "Error",
				MessageBoxButton.OK, MessageBoxImage.Error);
			return;
		}

		MessageBox.Show("Your password has now been changed", "Black Book",
			MessageBoxButton.OK, MessageBoxImage.Information);
		DialogResult = true;
		Close();
	}


	private void Cancel_Click (object sender, RoutedEventArgs e) {
		this.Close();
	}
}
