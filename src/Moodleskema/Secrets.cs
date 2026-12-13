using System;
using System.Security.Cryptography;
using System.Text;

namespace Moodleskema;

/// <summary>
/// Scrambles the calendar link with Windows DPAPI before it is written to disk, so only the same
/// Windows user on the same PC can read it back.
/// </summary>
internal static class Secrets
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("moodleskema.exe/kalenderlink");

    public static string Protect(string text) =>
        Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(text), Entropy, DataProtectionScope.CurrentUser));

    public static string Unprotect(string stored) =>
        Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored), Entropy, DataProtectionScope.CurrentUser));
}
