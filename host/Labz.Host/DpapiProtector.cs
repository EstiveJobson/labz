using System.Security.Cryptography;
using Labz.Bridge;

namespace Labz.Host;

/// <summary>
/// Protects the xAI key with Windows DPAPI for the current user (AI-1). Only this Windows account on this
/// PC can read the stored bytes back. ProtectedData ships with the Windows Desktop runtime, so no package is added.
/// </summary>
internal sealed class DpapiProtector : ISecretProtector
{
    // Fixed extra entropy: another app running as the same user cannot read the file with a plain call.
    private static readonly byte[] Entropy = "LABZ assistant credential v1"u8.ToArray();

    public byte[] Protect(byte[] data) => ProtectedData.Protect(data, Entropy, DataProtectionScope.CurrentUser);

    public byte[] Unprotect(byte[] data) => ProtectedData.Unprotect(data, Entropy, DataProtectionScope.CurrentUser);
}
