using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace PurgeX;

/// <summary>Aba PURGEX MANUTENÇÃO \u00B7 Instalar apps: essenciais pós-formatação pelo winget.</summary>
public partial class AppsPage : UserControl
{
    private List<InstallableApp>? _installApps;
    private bool _appsBusy, _appsStop;

    public AppsPage() => InitializeComponent();

    /// <summary>Configurações usadas apenas para registrar a instalação no diário de alterações.</summary>
    public AppSettings Settings { get; set; } = null!;

    public void Init() => _ = InitAppsAsync();

    public bool IsBusy => _appsBusy;

    private async Task InitAppsAsync()
    {
        if (_appsBusy) return;
        AppsStatus.Text = "Verificando apps instalados...";
        BtnAppsInstall.IsEnabled = false;
        try
        {
            // Registry dos 3 hives fora da thread da interface; só a atribuição final volta para a UI.
            var names = await Task.Run(AppInstaller.InstalledNames);
            if (_installApps == null)
            {
                _installApps = AppInstaller.Catalog();
                var view = new System.Windows.Data.ListCollectionView(_installApps);
                view.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription(nameof(InstallableApp.Category)));
                AppsList.ItemsSource = view;
                AppInstaller.ApplyInstalled(_installApps, names);
                foreach (var a in _installApps) a.Selected = a.PreSelect && !a.Installed;
            }
            else AppInstaller.ApplyInstalled(_installApps, names);

            bool winget = AppInstaller.WingetAvailable;
            NoAppsPanel.Visibility = (_installApps?.Count ?? 0) == 0 ? Visibility.Visible : Visibility.Collapsed;
            BtnAppsStore.Visibility = winget ? Visibility.Collapsed : Visibility.Visible;
            BtnAppsInstall.IsEnabled = winget;
            int installed = _installApps?.Count(a => a.Installed) ?? 0;
            AppsStatus.Text = winget
                ? $"{installed} de {_installApps?.Count ?? 0} já instalados. Use ESSENCIAIS para marcar os recomendados ou marque o que quiser."
                : "O instalador de aplicativos da Microsoft não foi encontrado. Abra a Microsoft Store pelo botão abaixo, atualize o “Instalador de Aplicativo” e depois volte a esta página.";
        }
        catch (Exception ex)
        {
            BtnAppsStore.Visibility = Visibility.Collapsed;
            BtnAppsInstall.IsEnabled = false;
            AppsStatus.Text = "Não foi possível verificar os apps. Tente atualizar a página. (" + ex.Message + ")";
        }
    }

    private void BtnAppsEssentials_Click(object sender, RoutedEventArgs e)
    {
        if (_installApps == null || _appsBusy) return;
        foreach (var a in _installApps) a.Selected = a.PreSelect && !a.Installed;
        AppsStatus.Text = "Essenciais selecionados. Revise a lista e clique em INSTALAR SELECIONADOS.";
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
        // Página do "Instalador de Aplicativo" (App Installer), que traz o winget.
        try { Process.Start(new ProcessStartInfo("ms-windows-store://pdp/?productid=9NBLGGH4NNS1") { UseShellExecute = true }); }
        catch (Exception ex) { AppsStatus.Text = $"Não foi possível abrir a Microsoft Store: {ex.Message}"; }
    }

    private void BtnAppsInstall_Click(object sender, RoutedEventArgs e) => _ = InstallAppsAsync();

    private async Task InstallAppsAsync()
    {
        if (_installApps == null) return;
        if (_appsBusy) { _appsStop = true; BtnAppsInstall.IsEnabled = false; AppsStatus.Text = "Parando após o app atual..."; return; }

        var sel = _installApps.Where(a => a.Selected && !a.Installed).ToList();
        if (sel.Count == 0) { AppsStatus.Text = "Selecione pelo menos um app para instalar."; return; }
        if (sel.Any(a => a.WingetId == "RARLab.WinRAR") && sel.Any(a => a.WingetId == "7zip.7zip"))
        {
            var r = ThemedDialog.Show("WinRAR e 7-Zip fazem a mesma coisa. Instalar os dois mesmo assim?", "Instalar App",
                                    MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
        }

        _appsBusy = true; _appsStop = false;
        BtnAppsInstall.Content = "PARAR";
        System.Windows.Automation.AutomationProperties.SetName(BtnAppsInstall, "Parar instalação de apps");
        foreach (var a in sel) a.Status = "Na fila.";
        int ok = 0, done = 0;
        var failed = new List<string>();
        AppsProgress.ScaleX = 0;

        foreach (var app in sel)
        {
            if (_appsStop) { app.Status = "Não instalado (parado)."; continue; }
            AppsStatus.Text = $"Instalando {app.Name} ({done + 1} de {sel.Count})... Isso pode levar alguns minutos.";
            app.Status = "Instalando...";
            try
            {
                var (success, msg) = await AppInstaller.InstallAsync(app, CancellationToken.None);
                app.Status = msg;
                if (success) { ok++; app.Selected = false; }
                else failed.Add(app.Name);
            }
            catch (Exception ex) { app.Status = "Não foi possível instalar: " + ex.Message; failed.Add(app.Name); }
            done++;
            AppsProgress.ScaleX = (double)done / sel.Count;
        }

        AppInstaller.ApplyInstalled(_installApps, await Task.Run(AppInstaller.InstalledNames));
        _appsBusy = false;
        BtnAppsInstall.Content = "INSTALAR SELECIONADOS";
        System.Windows.Automation.AutomationProperties.SetName(BtnAppsInstall, "Instalar aplicativos selecionados");
        BtnAppsInstall.IsEnabled = true;
        AppsStatus.Text = $"{ok} de {sel.Count} instalados." +
                          (failed.Count > 0 ? $" Não foi possível instalar: {string.Join(", ", failed)}." : "") +
                          (_appsStop ? " Instalação interrompida." : ok == sel.Count ? " Tudo pronto." : "");
        ChangeJournal.Record(Settings, "App", "Instalar aplicativos",
            $"{string.Join(", ", sel.Select(a => a.Name))} \u00B7 {ok}/{sel.Count} instalados");
        try { Settings?.AddActionLog($"Instalar apps ({ok}/{sel.Count})", failed.Count == 0 && !_appsStop ? "ok" : "com falhas"); } catch { }
    }
}
