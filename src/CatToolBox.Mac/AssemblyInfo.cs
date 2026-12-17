using System.Runtime.Versioning;

// The Avalonia shell is built everywhere (the solution builds on Windows CI) but only runs on macOS.
[assembly: SupportedOSPlatform("macos")]
