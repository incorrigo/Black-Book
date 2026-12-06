using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace BlackBook.Views;

internal static class EditorContents {
	public static void Release (Window window) {
		window.DataContext = null;
		if (window.Content is DependencyObject content) ClearInputs(content);
	}

	private static void ClearInputs (DependencyObject item) {
		if (item is TextBox text) {
			BindingOperations.ClearBinding(text, TextBox.TextProperty);
			text.IsUndoEnabled = false;
			text.Clear();
			return;
		}
		if (item is ComboBox { IsEditable: true } combo) {
			combo.SelectedItem = null;
			combo.Text = string.Empty;
			if (combo.Template?.FindName("PART_EditableTextBox", combo) is TextBox input) ClearInputs(input);
			return;
		}
		if (item is ItemsControl) return;
		foreach (var child in LogicalTreeHelper.GetChildren(item).OfType<DependencyObject>())
			ClearInputs(child);
	}
}
