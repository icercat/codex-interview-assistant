using System.Security.Cryptography;
using System.Text;
namespace InterviewAssistant.Desktop.Platform;
public sealed class SecretStore(string root)
{
    private string PathFor(string endpoint) => Path.Combine(root, "secrets-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(EndpointPolicy.Normalize(endpoint)))) + ".bin");
    public void Save(string endpoint, string key)
    {
        Directory.CreateDirectory(root);
        var encrypted = ProtectedData.Protect(Encoding.UTF8.GetBytes(key.Trim()), Encoding.UTF8.GetBytes(EndpointPolicy.Normalize(endpoint)), DataProtectionScope.CurrentUser);
        var path = PathFor(endpoint); File.WriteAllBytes(path + ".tmp", encrypted); File.Move(path + ".tmp", path, true);
    }
    public string Load(string endpoint)
    {
        var path = PathFor(endpoint); if (!File.Exists(path)) return "";
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path), Encoding.UTF8.GetBytes(EndpointPolicy.Normalize(endpoint)), DataProtectionScope.CurrentUser)); }
        catch (CryptographicException) { return ""; }
    }
    public void Remove(string endpoint) => File.Delete(PathFor(endpoint));
}
