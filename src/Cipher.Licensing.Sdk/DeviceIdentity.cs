using System.Security.Cryptography;
using System.Text;

namespace Cipher.Licensing.Sdk;

public interface IDeviceIdentityProvider
{
    string GetDeviceFingerprint();
}

public sealed class DefaultDeviceIdentityProvider : IDeviceIdentityProvider
{
    public string GetDeviceFingerprint()
    {
        var material = string.Join('|', Environment.MachineName, Environment.OSVersion.VersionString,
            Environment.ProcessorCount, Environment.UserDomainName);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(material)));
    }
}
