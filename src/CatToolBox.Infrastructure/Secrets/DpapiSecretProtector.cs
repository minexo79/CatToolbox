using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace CatToolBox.Infrastructure.Secrets;

/// <summary>Windows DPAPI, current-user scope: the files under secrets\ only decrypt for this Windows account.</summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiSecretProtector : ISecretProtector
{
    public byte[] Protect(byte[] plain) => ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);

    public byte[] Unprotect(byte[] data) => ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser);
}
