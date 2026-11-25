using PurgeX;

namespace PurgeX.Tests;

internal static class Program
{
    private static int Main()
    {
        var r = new Runner();

        r.Test("SFC: extrai percentual de linha em português", () =>
            Assert.Equal(42, CoreLogic.ParsePercent("Verificação 42% concluída.")));

        r.Test("DISM: extrai percentual decimal", () =>
            Assert.Equal(100, CoreLogic.ParsePercent("A operação foi concluída com êxito. 100.0%")));

        r.Test("Progresso entre colchetes", () =>
            Assert.Equal(75, CoreLogic.ParsePercent("[==============               ] 75%")));

        r.Test("Porcentagem ausente retorna nulo", () =>
            Assert.True(CoreLogic.ParsePercent("Reparando arquivos...") is null));

        r.Test("Porcentagem inválida (150%) é ignorada", () =>
            Assert.True(CoreLogic.ParsePercent("etc 150% etc") is null));

        r.Test("Tempo decorrido em minutos", () =>
            Assert.Equal("01:23", CoreLogic.FormatElapsed(TimeSpan.FromSeconds(83))));

        r.Test("Tempo decorrido em horas", () =>
            Assert.Equal("01:02:03", CoreLogic.FormatElapsed(TimeSpan.FromSeconds(3723))));

        r.Test("Janela ocupando o monitor = tela cheia", () =>
            Assert.True(CoreLogic.IsFullscreen(1920, 1080, 1920, 1080)));

        r.Test("Janela em tela cheia sem bordas com pequeno desconto", () =>
            Assert.True(CoreLogic.IsFullscreen(1912, 1072, 1920, 1080)));

        r.Test("Janela grande em monitor menor não é tela cheia", () =>
            Assert.False(CoreLogic.IsFullscreen(1280, 720, 1920, 1080)));

        r.Test("Dimensões inválidas não são tela cheia", () =>
            Assert.False(CoreLogic.IsFullscreen(0, 0, 1920, 1080)));

        r.Test("Uso de RAM calculado a partir de bytes livres", () =>
            Assert.Equal(80, CoreLogic.UsedPercent(1000, 200)));

        r.Test("Auto-clean dispara quando RAM passa do limite", () =>
            Assert.True(CoreLogic.ShouldAutoClean(1000, 200, 70)));

        r.Test("Auto-clean não dispara abaixo do limite", () =>
            Assert.False(CoreLogic.ShouldAutoClean(1000, 400, 70)));

        r.Test("Auto-clean protegido contra leitura inválida de RAM", () =>
            Assert.False(CoreLogic.ShouldAutoClean(0, 0, 70)));

        r.Test("Auto-clean não dispara com RAM cheia de livre", () =>
            Assert.False(CoreLogic.ShouldAutoClean(1000, 1000, 70)));

        r.Test("Preset de jogos exclui hibernação", () =>
            Assert.False(CoreLogic.IsGameSafeTweak("hibernation")));

        r.Test("Preset de jogos exclui CompactOS", () =>
            Assert.False(CoreLogic.IsGameSafeTweak("compactos")));

        r.Test("IDs de ajuste são comparados sem diferenciar maiúsculas", () =>
            Assert.False(CoreLogic.IsGameSafeTweak("HIBERNATION")));

        r.Test("Preset de jogos mantém ajustes seguros", () =>
            Assert.True(CoreLogic.IsGameSafeTweak("power") && CoreLogic.IsGameSafeTweak("gamemode")));

        r.Test("Economia de bateria usa apps em segundo plano e animações", () =>
            Assert.True(CoreLogic.IsBatterySaverTweak("backgroundapps") && CoreLogic.IsBatterySaverTweak("visualfx")));

        r.Test("Economia de bateria não mexe no plano de energia", () =>
            Assert.False(CoreLogic.IsBatterySaverTweak("power")));

        r.Test("Confirmação lista ajustes e avisa sobre reversibilidade", () =>
        {
            var msg = CoreLogic.BuildImpactMessage("Máximo desempenho", new[] { "Plano de energia", "Hibernação" }, "Pode exigir reinício.");
            Assert.True(msg.Contains("Máximo desempenho"));
            Assert.True(msg.Contains("Plano de energia"));
            Assert.True(msg.Contains("Hibernação"));
            Assert.True(msg.Contains("Restaurar originais"));
            Assert.True(msg.Contains("Pode exigir reinício."));
        });

        r.Test("Confirmação resume listas longas", () =>
        {
            var items = Enumerable.Range(1, 15).Select(i => "Ajuste " + i).ToArray();
            var msg = CoreLogic.BuildImpactMessage("Preset", items, "");
            Assert.True(msg.Contains("Ajuste 10"));
            Assert.True(msg.Contains("e mais 5 ajuste(s)"));
            Assert.False(msg.Contains("Ajuste 11"));
        });

        r.Test("Gravação atômica substitui o arquivo sem deixar .tmp", () =>
        {
            string dir = Path.Combine(Path.GetTempPath(), "PurgeX-Tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "settings.json");
                File.WriteAllText(path, "antigo");
                CoreLogic.AtomicWriteAllText(path, "novo");
                Assert.Equal("novo", File.ReadAllText(path));
                Assert.False(File.Exists(path + ".tmp"));
            }
            finally { Directory.Delete(dir, true); }
        });

        r.Test("Confirmação do undo identifica a ação e a quantidade", () =>
        {
            var msg = CoreLogic.BuildUndoConfirmation("Máximo desempenho", new DateTime(2026, 11, 24, 10, 30, 0), 7);
            Assert.True(msg.Contains("Máximo desempenho"));
            Assert.True(msg.Contains("24/11 10:30"));
            Assert.True(msg.Contains("7 ajuste(s)"));
        });

        r.Test("Página inicial mapeia para o botão certo da sidebar", () =>
        {
            Assert.Equal("NavOptimize", CoreLogic.NavNameForPage("PageOptimize"));
            Assert.Equal("NavMakerPorts", CoreLogic.NavNameForPage("PageMakerPorts"));
            Assert.Equal("NavRepair", CoreLogic.NavNameForPage("PageRepair"));
            Assert.True(CoreLogic.NavNameForPage("Page") is null);
            Assert.True(CoreLogic.NavNameForPage(null) is null);
        });

        r.Test("URL de releases gera a URL da API ou desativa a consulta", () =>
        {
            Assert.Equal("https://api.github.com/repos/srpapai/purgex/releases/latest",
                         CoreLogic.ApiUrlFromReleasesUrl("https://github.com/srpapai/purgex/releases/latest"));
            Assert.True(CoreLogic.ApiUrlFromReleasesUrl("") is null);
            Assert.True(CoreLogic.ApiUrlFromReleasesUrl("https://outro-site.com/x/y") is null);
        });

        r.Test("Feed escolhido pelo usuário vence o padrão do build", () =>
        {
            Assert.Equal("https://github.com/user/repo/releases/latest",
                         CoreLogic.EffectiveFeedUrl("https://github.com/user/repo/releases/latest", true,
                                                    "outro", true, "padrao"));
            Assert.Equal("", CoreLogic.EffectiveFeedUrl("Padrao", false, null, true, "padrao"));
            Assert.Equal("build", CoreLogic.EffectiveFeedUrl(null, false, "build", false, "padrao"));
            Assert.Equal("padrao", CoreLogic.EffectiveFeedUrl(null, false, null, false, "padrao"));
        });

        r.Test("Verificação automática respeita intervalo e feed desativado", () =>
        {
            var now = new DateTime(2026, 11, 24, 12, 0, 0, DateTimeKind.Utc);
            const string feed = "https://github.com/user/repo/releases/latest";
            Assert.True(CoreLogic.ShouldCheckForUpdates(true, feed, null, 24, now));
            Assert.False(CoreLogic.ShouldCheckForUpdates(true, "", null, 24, now));
            Assert.False(CoreLogic.ShouldCheckForUpdates(false, feed, null, 24, now));
            Assert.False(CoreLogic.ShouldCheckForUpdates(true, feed, now.AddHours(-23), 24, now));
            Assert.True(CoreLogic.ShouldCheckForUpdates(true, feed, now.AddHours(-25), 24, now));
        });

        r.Test("Comparação de versões aceita tags com 'v' e sem patch", () =>
        {
            Assert.True(CoreLogic.IsNewerVersion("0.18.0", "v0.19"));
            Assert.True(CoreLogic.IsNewerVersion("0.18.0", "0.18.1"));
            Assert.False(CoreLogic.IsNewerVersion("0.18.0", "v0.18"));
            Assert.False(CoreLogic.IsNewerVersion("0.18.0", "latest"));
        });

        r.Test("OC: extrai velocidade do part number da memória", () =>
        {
            Assert.Equal(3200, OcAdvisor.LabelMhz("TEAMGROUP-UD4-3200"));
            Assert.Equal(3600, OcAdvisor.LabelMhz("F4-3600C18D-16GTZ"));
            Assert.Equal(0, OcAdvisor.LabelMhz("Sem velocidade"));
        });

        r.Test("OC: perfil desligado sugere EXPO/XMP", () =>
        {
            var advice = OcAdvisor.Analyze(new OcAdviceInput
            {
                CpuName = "AMD Ryzen 7 5700X",
                BoardMaker = "ASUSTeK COMPUTER INC.",
                RamConfiguredMhz = 2666,
                RamRatedMhz = 3200,
                RamLabelMhz = 3200,
                RamModules = 2,
                CpuSensorsOk = true
            });
            var profile = advice.First(a => a.Title.Contains("perfil da memória"));
            Assert.True(profile.Suggestion.Contains("3200 MT/s"));
            Assert.True(profile.Where.Contains("AI Tweaker"));
        });

        r.Test("OC: erros WHEA vêm antes de qualquer sugestão de aumento", () =>
        {
            var advice = OcAdvisor.Analyze(new OcAdviceInput
            {
                CpuName = "AMD Ryzen 7 5700X",
                RamModules = 2,
                CpuSensorsOk = true,
                WheaErrors = 2,
                RamConfiguredMhz = 3200,
                RamLabelMhz = 3200
            });
            Assert.True(advice[0].Title.Contains("Estabilize"));
            Assert.False(advice.Any(a => a.Title.Contains("Boost Clock Override")));
        });

        r.Test("OC: sensores ausentes bloqueiam sugestão de PBO", () =>
        {
            var advice = OcAdvisor.Analyze(new OcAdviceInput
            {
                CpuName = "AMD Ryzen 7 5700X",
                RamConfiguredMhz = 3200,
                RamLabelMhz = 3200,
                RamModules = 2,
                CpuSensorsOk = false
            });
            Assert.True(advice.Any(a => a.Title.Contains("sensores internos")));
            Assert.False(advice.Any(a => a.Title.Contains("Precision Boost")));
        });

        r.Test("OC: kits misturados recebem aviso sem overclock de memória", () =>
        {
            var advice = OcAdvisor.Analyze(new OcAdviceInput
            {
                CpuName = "AMD Ryzen 7 5700X",
                RamConfiguredMhz = 3200,
                RamRatedMhz = 3200,
                RamLabelMhz = 3200,
                RamModules = 2,
                RamMixedKits = true,
                CpuSensorsOk = true
            });
            var mixed = advice.First(a => a.Title.Contains("Kits de memória diferentes"));
            Assert.True(mixed.Suggestion.Contains("Mantenha 3200 MT/s"));
        });

        r.Test("OC: Ryzen Master aparece como opção quando instalado", () =>
        {
            var advice = OcAdvisor.Analyze(new OcAdviceInput
            {
                CpuName = "AMD Ryzen 7 5700X",
                RamConfiguredMhz = 3200,
                RamLabelMhz = 3200,
                RamModules = 2,
                CpuSensorsOk = true,
                RyzenMasterInstalled = true
            });
            var pbo = advice.First(a => a.Title.Contains("Precision Boost"));
            Assert.True(pbo.Where.Contains("Ryzen Master"));
            Assert.True(pbo.Why.Contains("em tempo real"));
        });

        r.Test("OC: GPU AMD sugere Adrenalin, não NVML", () =>
        {
            var advice = OcAdvisor.Analyze(new OcAdviceInput
            {
                CpuName = "AMD Ryzen 7 5700X",
                GpuName = "AMD Radeon RX 7600",
                RamConfiguredMhz = 3200,
                RamLabelMhz = 3200,
                RamModules = 2,
                CpuSensorsOk = true
            });
            var gpu = advice.First(a => a.Title.Contains("GPU AMD"));
            Assert.True(gpu.Where.Contains("Adrenalin"));
            Assert.False(advice.Any(a => a.Title.Contains("GPU NVIDIA")));
        });

        r.Test("OC: GPU NVIDIA acima do padrão pede restaurar", () =>
        {
            var advice = OcAdvisor.Analyze(new OcAdviceInput
            {
                CpuName = "Intel Core i7-12700K",
                GpuName = "NVIDIA GeForce RTX 4070",
                GpuIsNvidia = true,
                GpuNvmlAvailable = true,
                GpuPowerLimitW = 260,
                GpuPowerDefaultW = 200,
                RamConfiguredMhz = 3200,
                RamLabelMhz = 3200,
                RamModules = 2,
                CpuSensorsOk = true
            });
            var gpu = advice.First(a => a.Title.Contains("acima do limite"));
            Assert.True(gpu.Suggestion.Contains("200 W"));
        });

        r.Test("OC: cenário estável e sem gargalo não inventa recomendação", () =>
        {
            var advice = OcAdvisor.Analyze(new OcAdviceInput
            {
                CpuName = "Processador não identificado",
                RamConfiguredMhz = 3200,
                RamRatedMhz = 3200,
                RamLabelMhz = 3200,
                RamModules = 2,
                RamDualChannel = true,
                CpuSensorsOk = true,
                CpuTempC = 65,
                GpuTempC = 60
            });
            Assert.Equal(1, advice.Count);
            Assert.Equal("INFO", advice[0].Priority);
        });

        r.Test("Histórico: linha mostra data, nome, detalhe e ausência de desfazer", () =>
        {
            var when = new DateTime(2026, 11, 24, 16, 42, 0);
            string withUndo = CoreLogic.ChangeLine(when, "Ajuste: HAGS", "1 ajuste", true);
            Assert.True(withUndo.Contains("24/11 16:42"));
            Assert.True(withUndo.Contains("Ajuste: HAGS"));
            Assert.True(withUndo.Contains("1 ajuste"));
            Assert.True(!withUndo.Contains("sem desfazer"));

            string irreversible = CoreLogic.ChangeLine(when, "", "Lixeira esvaziada", false);
            Assert.True(irreversible.Contains("Alteração"));
            Assert.True(irreversible.Contains("sem desfazer automático"));
        });

        r.Test("Histórico: detalhe longo é cortado sem estourar o relatório", () =>
        {
            string longDetail = new string('x', 200);
            string line = CoreLogic.ChangeLine(DateTime.Now, "Instalar apps", longDetail, false);
            Assert.True(line.Contains("…"));
            Assert.True(line.Length < 160);
        });

        return r.Finish();
    }
}

internal sealed class Runner
{
    private int _passed, _failed;

    public void Test(string name, Action assertion)
    {
        try { assertion(); _passed++; Console.WriteLine("  OK   " + name); }
        catch (Exception ex) { _failed++; Console.WriteLine("  FALHA " + name + " -> " + ex.Message); }
    }

    public int Finish()
    {
        Console.WriteLine();
        Console.WriteLine($"Resultado: {_passed} passaram, {_failed} falharam.");
        return _failed == 0 ? 0 : 1;
    }
}

internal static class Assert
{
    public static void True(bool condition, string? message = null)
    {
        if (!condition) throw new Exception(message ?? "Esperado verdadeiro.");
    }

    public static void False(bool condition, string? message = null) => True(!condition, message);

    public static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"Esperado '{expected}', obtido '{actual}'.");
    }
}
