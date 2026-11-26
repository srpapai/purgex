using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>Aba PURGEX MANUTENÃ‡ÃƒO Â· Instalar apps: essenciais pÃ³s-formataÃ§Ã£o pelo winget.</summary>
public partial class AppsPage : UserControl
{
    private List<InstallableApp>? _installApps;
    private bool _appsBusy, _appsStop;

    public AppsPage() => InitializeComponent();

    /// <summary>ConfiguraÃ§Ãµes usadas apenas para registrar a instalaÃ§Ã£o no diÃ¡rio de alteraÃ§Ãµes.</summary>
    public AppSettings Settings { get; set; } = null!;

    public void Init() => _ = InitAppsAsync();

    public bool IsBusy => _appsBusy;

    private async Task InitAppsAsync()
    {
        if (_appsBusy) return;
        // Registry dos 3 hives fora da thread da interface; sÃ³ a atribuiÃ§Ã£o final volta para a UI.
        var names = await Task.Run(AppInstaller.InstalledNames);
        if (_installApps == null)
        {
            _installApps = AppInstaller.Catalog();
            AppsList.ItemsSource = _installApps;
            AppInstaller.ApplyInstalled(_installApps, names);
            foreach (var a in _installApps) a.Selected = a.PreSelect && !a.Installed;
        }
        else AppInstaller.ApplyInstalled(_installApps, names);

        bool winget = AppInstaller.WingetAvailable;
        BtnAppsStore.Visibility = winget ? Visibility.Collapsed : Visibility.Visible;
        BtnAppsInstall.IsEnabled = winget;
        int installed = _installApps.Count(a => a.Installed);
        AppsStatus.Text = winget
            ? $"{installed} de {_installApps.Count} jÃ¡ instalados. Marque o que quer e clique em INSTALAR SELECIONADOS."
            : "O winget nÃ£o foi encontrado. Em PC recÃ©m-formatado ele aparece depois que a Microsoft Store atualiza o " +
              "\"Instalador de Aplicativo\": use o botÃ£o abaixo, espere atualizar e abra esta pÃ¡gina de novo.";
    }

    private void BtnAppsAll_Click(object sender, RoutedEventArgs e)
    {
        if (_installApps == null || _appsBusy) return;
        foreach (var a in _installApps) a.Selected = !a.Installed;
    }

    private void BtnAppsNone_Click(object sender, RoutedEventArgs e)
    {
        if (_installApps == null || _appsBusy) return;
        foreach (var a in _installApps) a.Selected = false;
    }

    private void BtnAppsStore_Click(object sender, RoutedEventArgs e)
    {
        // PÃ¡gina do "Instalador de Aplicativo" (App Installer), que traz o winget.
        try { Process.Start(new ProcessStartInfo("ms-windows-store://pdp/?productid=9NBLGGH4NNS1") { UseShellExecute = true }); }
        catch (Exception ex) { AppsStatus.Text = $"NÃ£o foi possÃ­vel abrir a Microsoft Store: {ex.Message}"; }
    }

    private void BtnAppsInstall_Click(object sender, RoutedEventArgs e) => _ = InstallAppsAsync();

    private async Task InstallAppsAsync()
    {
        if (_installApps == null) return;
        if (_appsBusy) { _appsStop = true; BtnAppsInstall.IsEnabled = false; AppsStatus.Text = "Parando depois do app atualâ€¦"; return; }

        var sel = _installApps.Where(a => a.Selected && !a.Installed).ToList();
        if (sel.Count == 0) { AppsStatus.Text = "Nenhum app selecionado."; return; }
        if (sel.Any(a => a.WingetId == "RARLab.WinRAR") && sel.Any(a => a.WingetId == "7zip.7zip"))
        {
            var r = ThemedDialog.Show("WinRAR e 7-Zip fazem a mesma coisa. Instalar os dois mesmo assim?", "Instalar apps",
                                    MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
        }

        _appsBusy = true; _appsStop = false;
        BtnAppsInstall.Content = "PARAR";
        foreach (var a in sel) a.Status = "Na fila.";
        int ok = 0, done = 0;
        var failed = new List<string>();
        AppsProgress.ScaleX = 0;

        foreach (var app in sel)
        {
            if (_appsStop) { app.Status = "NÃ£o instalado (parado)."; continue; }
            AppsStatus.Text = $"Instalando {app.Name} ({done + 1} de {sel.Count})â€¦ baixando do site oficial, pode levar alguns minutos.";
            app.Status = "Instalandoâ€¦";
            try
            {
                var (success, msg) = await AppInstaller.InstallAsync(app, CancellationToken.None);
                app.Status = msg;
                if (success) { ok++; app.Selected = false; }
                else failed.Add(app.Name);
            }
            catch (Exception ex) { app.Status = $"Falhou: {ex.Message}"; failed.Add(app.Name); }
            done++;
            AppsProgress.ScaleX = (double)done / sel.Count;
        }

        AppInstaller.ApplyInstalled(_installApps, await Task.Run(AppInstaller.InstalledNames));
        _appsBusy = false;
        BtnAppsInstall.Content = "INSTALAR SELECIONADOS";
        BtnAppsInstall.IsEnabled = true;
        AppsStatus.Text = $"{ok} de {sel.Count} instalados." +
                          (failed.Count > 0 ? $" Falharam: {string.Join(", ", failed)} (veja o motivo na lista)." : "") +
                          (_appsStop ? " InstalaÃ§Ã£o interrompida." : "");
        ChangeJournal.Record(Settings, "App", "Instalar aplicativos",
            $"{string.Join(", ", sel.Select(a => a.Name))} Â· {ok}/{sel.Count} instalados");
    }
}
