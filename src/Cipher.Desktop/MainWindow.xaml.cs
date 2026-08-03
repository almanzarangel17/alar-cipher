using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Cipher.Licensing.Sdk;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using WpfColor = System.Windows.Media.Color;
using WpfMessageBox = System.Windows.MessageBox;

namespace Cipher.Desktop;

public partial class MainWindow : Window
{
    private CipherLicenseClient _client = null!;
    private bool _lastValidationIsValid;
    private string? _licenseSuggestedTarget;
    private readonly string _storageDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cipher", "Licensing");
    private string SettingsPath => Path.Combine(_storageDirectory, "desktop-settings.json");

    public MainWindow() => InitializeComponent();

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        RebuildClient();
        LoadDesktopSettings();
        await ValidateAndRenderAsync();
    }

    private void RebuildClient()
    {
        Uri? server = Uri.TryCreate(ServerUrlBox.Text.Trim(), UriKind.Absolute, out var parsed) ? parsed : null;
        _client = new(new CipherLicenseOptions
        {
            StorageDirectory = _storageDirectory,
            ServerBaseUri = server,
            RequireRevocationPackage = true,
            RequireActivationReceipt = true
        });
    }

    private async void ImportLicense_Click(object sender, RoutedEventArgs e)
    {
        var file = PickFile("Licencias Cipher (*.pql)|*.pql|Archivos JSON (*.json)|*.json");
        if (file is null) return;
        await RunBusyAsync(async () =>
        {
            await _client.InstallLicenseAsync(file);
            await ValidateAndRenderAsync();
        }, "No se pudo instalar la licencia");
    }

    private async void ImportTrust_Click(object sender, RoutedEventArgs e)
    {
        var file = PickFile("Paquete de claves (*.json)|*.json");
        if (file is null) return;
        await RunBusyAsync(async () =>
        {
            await _client.ImportTrustBundleAsync(file);
            await ValidateAndRenderAsync();
        }, "No se pudieron importar las claves");
    }

    private async void ImportRevocations_Click(object sender, RoutedEventArgs e)
    {
        var file = PickFile("Paquete de revocaciones (*.json)|*.json");
        if (file is null) return;
        await RunBusyAsync(async () =>
        {
            await _client.ImportRevocationsAsync(file);
            await ValidateAndRenderAsync();
        }, "No se pudieron importar las revocaciones");
    }

    private async void Sync_Click(object sender, RoutedEventArgs e)
    {
        RebuildClient();
        await RunBusyAsync(async () =>
        {
            var result = await _client.SynchronizeAsync();
            if (!result.Succeeded)
                WpfMessageBox.Show(result.Message, "Sincronización", MessageBoxButton.OK, MessageBoxImage.Warning);
            await ValidateAndRenderAsync();
        }, "No se pudo sincronizar");
    }

    private async void Validate_Click(object sender, RoutedEventArgs e) =>
        await RunBusyAsync(async () => await ValidateAndRenderAsync(), "No se pudo validar");

    private void PickProtectedApp_Click(object sender, RoutedEventArgs e)
    {
        var file = PickFile("Aplicaciones Windows (*.exe)|*.exe|Todos los archivos (*.*)|*.*");
        if (file is null) return;
        ProtectedAppPathBox.Text = file;
        SaveDesktopSettings();
        UpdateLaunchState();
    }

    private void PickProtectedFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Selecciona la carpeta donde está instalada la aplicación protegida",
            UseDescriptionForTitle = true
        };
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        ProtectedAppPathBox.Text = dialog.SelectedPath;
        SaveDesktopSettings();
        UpdateLaunchState();
    }

    private void UseWebTarget_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_licenseSuggestedTarget)) return;
        ProtectedAppPathBox.Text = _licenseSuggestedTarget;
        SaveDesktopSettings();
        UpdateLaunchState();
    }

    private void ClearProtectedTarget_Click(object sender, RoutedEventArgs e)
    {
        ProtectedAppPathBox.Text = string.Empty;
        SaveDesktopSettings();
        UpdateLaunchState();
    }

    private async void OpenProtectedApp_Click(object sender, RoutedEventArgs e)
    {
        await RunBusyAsync(async () =>
        {
            var result = await ValidateAndRenderAsync();
            if (!result.IsValid)
            {
                WpfMessageBox.Show("La licencia no es válida. La aplicación protegida no se abrirá.",
                    "Acceso bloqueado", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var target = ProtectedAppPathBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(target))
            {
                WpfMessageBox.Show("Selecciona una carpeta, un .exe, una URL o un protocolo de la aplicación protegida.",
                    "Aplicación protegida", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            SaveDesktopSettings();
            LaunchProtectedTarget(target);
        }, "No se pudo abrir la aplicación protegida");
    }

    private void ProtectedAppPathBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateLaunchState();

    private void ProtectedAppPathBox_LostFocus(object sender, RoutedEventArgs e) => SaveDesktopSettings();

    private async Task<CipherValidationResult> ValidateAndRenderAsync()
    {
        var result = await _client.ValidateOfflineAsync();
        _licenseSuggestedTarget = result.ProtectedApplicationTarget;
        RenderValidation(result);
        return result;
    }

    private void RenderValidation(CipherValidationResult result)
    {
        _lastValidationIsValid = result.IsValid;
        ProtectedAppPathBox.Text = result.ProtectedApplicationTarget ?? string.Empty;
        StatusTitle.Text = result.IsValid ? "Licencia válida" : StatusTitleFor(result.Code);
        StatusMessage.Text = result.Message;
        StatusIndicator.Background = new SolidColorBrush(result.IsValid
            ? WpfColor.FromRgb(18, 18, 18)
            : WpfColor.FromRgb(158, 158, 152));
        LicenseDisplayNameText.Text = string.IsNullOrWhiteSpace(result.LicenseDisplayName) ? "-" : result.LicenseDisplayName;
        LicenseNumberText.Text = result.LicenseNumber ?? "-";
        ProductText.Text = result.ProductCode ?? "-";
        PlanText.Text = result.PlanCode ?? "-";
        ExpiryText.Text = result.ExpiresAt?.LocalDateTime.ToString("dd/MM/yyyy HH:mm") ?? "Sin límite";
        LastSyncText.Text = result.LastSynchronizedAt?.LocalDateTime.ToString("dd/MM/yyyy HH:mm") ?? "Nunca";
        ModeText.Text = result.Mode == "online" ? "Online" : "Offline";
        UpdateLaunchState();
    }

    private void UpdateLaunchState()
    {
        if (LaunchButton is null || ProtectedAppPathBox is null) return;

        var hasTarget = !string.IsNullOrWhiteSpace(ProtectedAppPathBox.Text);
        LaunchButton.IsEnabled = _lastValidationIsValid && hasTarget;
    }

    private void LaunchProtectedTarget(string target)
    {
        target = Environment.ExpandEnvironmentVariables(target.Trim());
        if (LooksLikeLocalPath(target) || File.Exists(target) || Directory.Exists(target))
        {
            LaunchLocalTarget(target);
            return;
        }

        if (Uri.TryCreate(target, UriKind.Absolute, out var uri) && IsAllowedLaunchUri(uri))
        {
            Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
            return;
        }

        LaunchLocalTarget(target);
    }

    private void LaunchLocalTarget(string target)
    {
        var fullPath = Path.GetFullPath(target);
        if (Directory.Exists(fullPath))
        {
            var executables = Directory.GetFiles(fullPath, "*.exe", SearchOption.TopDirectoryOnly);
            if (executables.Length == 0)
                throw new FileNotFoundException("La carpeta seleccionada no contiene un ejecutable .exe.", fullPath);
            if (executables.Length > 1)
                throw new InvalidOperationException("La carpeta contiene varios .exe. Selecciona el ejecutable exacto.");
            fullPath = executables[0];
        }

        if (!File.Exists(fullPath))
            throw new FileNotFoundException("No se encontró la aplicación protegida.", fullPath);

        Process.Start(new ProcessStartInfo(fullPath)
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(fullPath)
        });
    }

    private static bool LooksLikeLocalPath(string value) =>
        value.StartsWith(@"\\", StringComparison.Ordinal) ||
        value.Length > 2 && char.IsLetter(value[0]) && value[1] == ':' && (value[2] == '\\' || value[2] == '/');

    private static bool IsAllowedLaunchUri(Uri uri)
    {
        var scheme = uri.Scheme.ToLowerInvariant();
        return scheme is "http" or "https" || scheme is not ("file" or "javascript" or "data" or "vbscript");
    }

    private async Task RunBusyAsync(Func<Task> operation, string title)
    {
        BusyBar.Visibility = Visibility.Visible;
        IsEnabled = false;
        try { await operation(); }
        catch (Exception ex) { WpfMessageBox.Show(ex.Message, title, MessageBoxButton.OK, MessageBoxImage.Error); }
        finally
        {
            IsEnabled = true;
            BusyBar.Visibility = Visibility.Collapsed;
        }
    }

    private void LoadDesktopSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return;
            var settings = JsonSerializer.Deserialize<DesktopSettings>(File.ReadAllText(SettingsPath));
            ProtectedAppPathBox.Text = settings?.ProtectedApplicationTarget ?? string.Empty;
        }
        catch
        {
            ProtectedAppPathBox.Text = string.Empty;
        }
    }

    private void SaveDesktopSettings()
    {
        Directory.CreateDirectory(_storageDirectory);
        var settings = new DesktopSettings(ProtectedAppPathBox.Text.Trim());
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static string? PickFile(string filter)
    {
        var dialog = new OpenFileDialog { Filter = filter, CheckFileExists = true };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    private static string StatusTitleFor(string code) => code switch
    {
        "LICENSE_NOT_INSTALLED" => "Sin licencia",
        "TRUST_BUNDLE_REQUIRED" => "Faltan claves",
        "REVOCATION_PACKAGE_REQUIRED" => "Faltan revocaciones",
        "REVOCATION_PACKAGE_EXPIRED" => "Requiere conexión",
        "EXPIRED" => "Licencia vencida",
        "REVOKED" => "Licencia revocada",
        "DEVICE_MISMATCH" => "Otro dispositivo",
        "ACTIVATION_REQUIRED" => "Requiere activación",
        "ACTIVATION_EXPIRED" => "Activación vencida",
        _ => "Licencia no válida"
    };

    private sealed record DesktopSettings(string ProtectedApplicationTarget);
}
