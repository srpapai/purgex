using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace PurgeX;

/// <summary>Item da lista de periféricos detectados.</summary>
public sealed class PeriphVm
{
    public string Name { get; init; } = "";
    public string Kind { get; init; } = "";
    public string? SupportUrl { get; init; }
    public Visibility SupportVis => string.IsNullOrWhiteSpace(SupportUrl) ? Visibility.Collapsed : Visibility.Visible;
}

/// <summary>Detecção compartilhada de periféricos usada pelas abas Driver e Integração.</summary>
public static class PeripheralDetector
{
    public static string? GuessSupportUrl(string name)
    {
        string n = name.ToLowerInvariant();
        if (n.Contains("logitech")) return "https://support.logi.com/";
        if (n.Contains("razer")) return "https://support.razer.com/";
        if (n.Contains("corsair")) return "https://help.corsair.com/";
        if (n.Contains("steelseries")) return "https://support.steelseries.com/";
        if (n.Contains("hyperx")) return "https://support.hyperx.com/";
        if (n.Contains("asus") || n.Contains("rog")) return "https://www.asus.com/support/";
        if (n.Contains("msi")) return "https://www.msi.com/support";
        if (n.Contains("gigabyte") || n.Contains("aorus")) return "https://www.gigabyte.com/Support";
        if (n.Contains("sony") || n.Contains("dualshock") || n.Contains("dualsense") || n.Contains("playstation")) return "https://www.playstation.com/support/";
        if (n.Contains("xbox") || n.Contains("microsoft")) return "https://support.xbox.com/";
        return null;
    }

    public static async Task<IReadOnlyList<PeriphVm>> DetectAsync()
    {
        var list = new List<PeriphVm>();
        async Task AddSelector(string selector, string kind)
        {
            var devs = await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(selector);
            foreach (var d in devs)
            {
                string name = d.Name?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(name)) continue;
                list.Add(new PeriphVm { Name = name, Kind = kind, SupportUrl = GuessSupportUrl(name) });
            }
        }
        await AddSelector("{378DE44C-56EF-11D1-BC8C-00A0C91405DD}", "Mouse");
        await AddSelector("{884b96c3-56ef-11d1-bc8c-00a0c91405dd}", "Teclado");
        try
        {
            string render = Windows.Media.Devices.MediaDevice.GetAudioRenderSelector();
            string capture = Windows.Media.Devices.MediaDevice.GetAudioCaptureSelector();
            await AddSelector(render, "Áudio / Headset");
            await AddSelector(capture, "Microfone");
        }
        catch { }
        try
        {
            string gp = Windows.Devices.HumanInterfaceDevice.HidDevice.GetDeviceSelector(0x01, 0x05);
            string js = Windows.Devices.HumanInterfaceDevice.HidDevice.GetDeviceSelector(0x01, 0x04);
            await AddSelector(gp, "Controle / Gamepad");
            await AddSelector(js, "Controle / Joystick");
        }
        catch { }

        return list
            .GroupBy(x => x.Kind + "|" + x.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(x => x.Kind).ThenBy(x => x.Name)
            .ToList();
    }
}
