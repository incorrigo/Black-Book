using System.ComponentModel;
using System.Windows;

namespace BlackBook.Views;

// WPF's async event handlers yield to input. Hold this scope until the action finishes.
internal sealed class PendingSubmission : IDisposable {
	private static readonly HashSet<Window> Pending = new();
	private readonly Window _window;
	private readonly bool _wasEnabled;
	private bool _disposed;

	private PendingSubmission (Window window) {
		_window = window;
		_wasEnabled = window.IsEnabled;
		window.Closing += PreventClose;
		window.IsEnabled = false;
	}

	public static PendingSubmission? TryBegin (FrameworkElement sender) {
		var window = sender as Window ?? Window.GetWindow(sender);
		if (window is null || !Pending.Add(window)) return null;
		return new PendingSubmission(window);
	}

	private static void PreventClose (object? sender, CancelEventArgs e) => e.Cancel = true;

	public void Dispose () {
		if (_disposed) return;
		_disposed = true;
		Pending.Remove(_window);
		_window.Closing -= PreventClose;
		_window.IsEnabled = _wasEnabled;
	}
}
