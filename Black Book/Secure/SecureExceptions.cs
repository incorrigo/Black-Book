/////
/// INCORRIGO SYX DIGITAL COMMUNICATION SYSTEMS
/// h t t p s : / / i n c o r r i g o . i o /
////
/// Exceptional Exceptions Excellence

using System;
using System.IO;

namespace BlackBook.Security;

internal sealed class ProfileStateException (string message, Exception? cause = null) : IOException(message, cause) { }

public sealed class ProfileAlreadyExistsException : IOException {
	public ProfileAlreadyExistsException () : base("A profile with this name already exists. Choose another name.") { }
}

/// <summary>Thrown when the bundle unwrap fails because of a bad password.</summary>
public class ProfileAuthenticationException : Exception {
	public ProfileAuthenticationException (string message, Exception? inner = null)
		: base(message, inner) { }
}

/// <summary>Thrown when the profile data decrypt fails because of tampering.</summary>
public class ProfileDecryptionException : Exception {
	public ProfileDecryptionException (string message, Exception? inner = null)
		: base(message, inner) { }
}
