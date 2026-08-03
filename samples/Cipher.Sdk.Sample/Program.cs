using Cipher.Licensing.Sdk;

var storage = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Cipher", "SampleApp");
var client = new CipherLicenseClient(new CipherLicenseOptions
{
    StorageDirectory = storage,
    ServerBaseUri = new Uri("http://127.0.0.1:5209/"),
    RequireRevocationPackage = true,
    RequireActivationReceipt = true
});

if (args.Length == 1)
    await client.InstallLicenseAsync(args[0]);

var synchronization = await client.SynchronizeAsync();
Console.WriteLine(synchronization.Message);

var validation = await client.ValidateOfflineAsync();
Console.WriteLine($"{validation.Code}: {validation.Message}");

if (!validation.IsValid)
{
    Console.WriteLine("La aplicación protegida no debe continuar.");
    return 1;
}

Console.WriteLine("Licencia válida. La aplicación puede iniciar.");
return 0;
