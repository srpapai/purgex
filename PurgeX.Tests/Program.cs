using System.Text.Json;
using PurgeX;

namespace PurgeX.Tests;

internal static class Program
{
    private static int Main()
    {
        var r = new Runner();

        r.Test("DISM: recurso habilitado em inglês", () =>
            Assert.True(CoreLogic.DismFeatureEnabled("Feature Name : SMB1Protocol\nState : Enabled\n")));

        r.Test("DISM: recurso habilitado em português", () =>
            Assert.True(CoreLogic.DismFeatureEnabled("Nome do recurso : TelnetClient\nEstado : Habilitado\n")));

        r.Test("DISM: recurso desabilitado", () =>
            Assert.False(CoreLogic.DismFeatureEnabled("Nome do recurso : TFTP\nEstado : Desabilitado\n")));

        r.Test("DISM: habilitado pendente continua habilitado", () =>
            Assert.True(CoreLogic.DismFeatureEnabled("State : Enabled Pending\n")));

        r.Test("DISM: resposta vazia não é habilitado", () =>
            Assert.False(CoreLogic.DismFeatureEnabled("")));

        r.Test("Log: no fim, mantém só as últimas 300 linhas", () =>
        {
            string log = string.Join("\n", Enumerable.Range(1, 400).Select(i => "linha " + i));
            string result = CoreLogic.AppendBoundedLog(log, "nova\n", atEnd: true);
            Assert.Equal(300, result.Split('\n').Length);
            Assert.True(result.Contains("nova\n"));
            Assert.True(!result.Contains("linha 1\n"));
        });

        r.Test("Log: durante leitura, nenhuma linha é removida", () =>
        {
            string log = string.Join("\n", Enumerable.Range(1, 400).Select(i => "linha " + i));
            string result = CoreLogic.AppendBoundedLog(log, "nova\n", atEnd: false);
            Assert.Equal(log + "nova\n", result);
            Assert.True(result.StartsWith("linha 1\n"));
        });

        r.Test("Log: abaixo do limite, texto é preservado", () =>
            Assert.Equal("a\nb\n", CoreLogic.AppendBoundedLog("a\n", "b\n", atEnd: true)));

        r.Test("Log: limite personalizado também respeita a leitura", () =>
        {
            string log = string.Join("\n", Enumerable.Range(1, 10).Select(i => "linha " + i));
            Assert.Equal(log + "\nx", CoreLogic.AppendBoundedLog(log, "\nx", atEnd: false, maxLines: 2));
            Assert.Equal("linha 10\nx", CoreLogic.AppendBoundedLog(log, "\nx", atEnd: true, maxLines: 2));
        });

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

        r.Test("Tamanho de janela para teste ultrawide", () =>
        {
            var size = CoreLogic.ParseWindowSize("3440x1440");
            Assert.True(size.HasValue);
            Assert.Equal(3440d, size!.Value.Width);
            Assert.Equal(1440d, size.Value.Height);
        });

        r.Test("Tamanho de janela aceita X maiúsculo", () =>
            Assert.Equal(2560d, CoreLogic.ParseWindowSize("2560X1080")!.Value.Width));

        r.Test("Tamanho de janela sem separador é ignorado", () =>
            Assert.True(CoreLogic.ParseWindowSize("3440-1440") is null));

        r.Test("Tamanho absurdo de janela é ignorado", () =>
        {
            Assert.True(CoreLogic.ParseWindowSize("99999x1440") is null);
            Assert.True(CoreLogic.ParseWindowSize("3440x10") is null);
        });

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
            Assert.True(msg.Contains("Ajuste 12"));
            Assert.True(msg.Contains("e mais 3 ajuste(s)"));
            Assert.False(msg.Contains("Ajuste 13"));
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

        r.Test("Helpers de asset de atualização aceitam apenas setup confiável", () =>
        {
            Assert.Equal("PURGEX-Setup-0.73.189.exe", CoreLogic.SetupAssetNameForTag("v0.73.189"));
            Assert.Equal("PURGEX-Setup-0.73.189.exe", CoreLogic.SetupAssetNameForTag("0.73.189"));
            Assert.True(CoreLogic.IsTrustedSetupAssetName("PURGEX-Setup-0.73.189.exe"));
            Assert.True(!CoreLogic.IsTrustedSetupAssetName("PurgeX-v0.73.189.zip"));
            Assert.True(!CoreLogic.IsTrustedSetupAssetName("malware.exe"));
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

        // ---------------- Robustez do Corrigir erros ----------------

        r.Test("Reparo: sc.exe converte START_TYPE e STATE sem depender do idioma", () =>
        {
            const string qc = "SERVICE_NAME: Spooler\n  START_TYPE : 2 AUTO_START\n";
            const string query = "SERVICE_NAME: Spooler\n  STATE : 4 RUNNING\n";
            Assert.True(RepairLogic.TryParseScService(qc, query, out var info));
            Assert.Equal("AUTO_START", info!.StartType);
            Assert.Equal("RUNNING", info.Status);
        });

        r.Test("Reparo: estado pendente e inicialização manual", () =>
        {
            const string qc = "START_TYPE: 3 DEMAND_START";
            const string query = "STATE: 2 START_PENDING";
            Assert.True(RepairLogic.TryParseScService(qc, query, out var info));
            Assert.Equal("DEMAND_START", info!.StartType);
            Assert.Equal("START_PENDING", info.Status);
        });

        r.Test("Reparo: sc.exe inesperado não vira palpite", () =>
        {
            Assert.False(RepairLogic.TryParseScService("resposta sem START_TYPE", "STATE: 999", out _));
            Assert.False(RepairLogic.TryParseScService("START_TYPE: 9", "STATE: 4", out _));
            var fallback = RepairLogic.ParseScService("nada", "nada");
            Assert.Equal("DEMAND_START", fallback.StartType);
            Assert.Equal("UNKNOWN", fallback.Status);
        });

        r.Test("Reparo: JSON corrompido é recusado sem exceção", () =>
        {
            Assert.True(RepairLogic.FromJson("{") is null);
            Assert.True(RepairLogic.FromJson("") is null);
            Assert.True(RepairLogic.FromJson("null") is null);
        });

        r.Test("Reparo: snapshot inválida é limpa e avisa o que removeu", () =>
        {
            string json = JsonSerializer.Serialize(new
            {
                At = new DateTime(2026, 11, 25, 10, 0, 0),
                Services = new[]
                {
                    new { Name = "Spooler", StartType = "AUTO_START", Status = "RUNNING" },
                    new { Name = "bad name", StartType = "AUTO_START", Status = "RUNNING" },
                    new { Name = "BthServ", StartType = "ERRO", Status = "STOPPED" }
                },
                Adapters = new[]
                {
                    new { Name = "Wi-Fi", DeviceId = @"PCI\VEN_1234", Enabled = true },
                    new { Name = "Perigo", DeviceId = "id'com'aspas", Enabled = true }
                },
                Renames = new[]
                {
                    new { From = @"C:\Windows\SoftwareDistribution", To = @"C:\Windows\SoftwareDistribution.purgex-1" },
                    new { From = @"C:\Windows\Temp", To = @"C:\Users\Public" }
                }
            });

            Assert.True(RepairLogic.TryFromJson(json, out var snapshot, out string problem));
            Assert.True(problem.Contains("serviço"));
            Assert.True(problem.Contains("adaptador"));
            Assert.True(problem.Contains("pasta"));
            Assert.Equal(1, snapshot!.Services.Count);
            Assert.Equal(1, snapshot.Adapters.Count);
            Assert.Equal(1, snapshot.Renames.Count);
            Assert.Equal("Spooler", snapshot.Services[0].Name);
        });

        r.Test("Reparo: listas nulas no JSON viram listas vazias", () =>
        {
            var snapshot = new RepairSnapshot { Services = null!, Adapters = null!, Renames = null! };
            RepairLogic.Normalize(snapshot);
            Assert.True(snapshot.IsEmpty);
            Assert.Equal(0, snapshot.Services.Count);
            Assert.Equal(0, snapshot.Adapters.Count);
            Assert.Equal(0, snapshot.Renames.Count);
        });

        r.Test("Reparo: R só aceita renomes feitos pelo próprio app", () =>
        {
            Assert.True(RepairLogic.IsOwnBackupPath(@"C:\Windows\SoftwareDistribution",
                                                     @"C:\Windows\SoftwareDistribution.purgex-20261125"));
            Assert.False(RepairLogic.IsOwnBackupPath(@"C:\Windows\Temp", @"C:\Users\Public"));
            Assert.False(RepairLogic.IsOwnBackupPath("SoftwareDistribution", @"SoftwareDistribution.purgex-1"));
            Assert.False(RepairLogic.IsOwnBackupPath(@"C:\Windows\..\Users", @"C:\Windows\..\Users.purgex-1"));
        });

        r.Test("Reparo: tipo de inicialização desconhecido não vira demand", () =>
        {
            Assert.Equal("auto", RepairLogic.StartTypeToSc("AUTO_START"));
            Assert.Equal("disabled", RepairLogic.StartTypeToSc("Disabled"));
            bool threw = false;
            try { RepairLogic.StartTypeToSc("bogus"); }
            catch (InvalidOperationException) { threw = true; }
            Assert.True(threw);
        });

        r.Test("Reparo: reversão parcial remove só o que já voltou", () =>
        {
            var s1 = new RepairServiceState("Spooler", "AUTO_START", "RUNNING");
            var s2 = new RepairServiceState("BthServ", "DEMAND_START", "STOPPED");
            var a1 = new RepairAdapterState("Wi-Fi", @"PCI\VEN_1111", true);
            var a2 = new RepairAdapterState("Ethernet", @"PCI\VEN_2222", true);
            var r1 = new RepairRename(@"C:\Windows\SoftwareDistribution", @"C:\Windows\SoftwareDistribution.purgex-1");
            var r2 = new RepairRename(@"C:\Windows\System32\catroot2", @"C:\Windows\System32\catroot2.purgex-1");
            var snapshot = new RepairSnapshot
            {
                Services = new() { s1, s2 },
                Adapters = new() { a1, a2 },
                Renames = new() { r1, r2 }
            };

            RepairLogic.PruneRestored(snapshot, new[] { s1 }, new[] { a1 }, new[] { r1 });
            Assert.Equal(1, snapshot.Services.Count);
            Assert.Equal("BthServ", snapshot.Services[0].Name);
            Assert.Equal(1, snapshot.Adapters.Count);
            Assert.Equal("Ethernet", snapshot.Adapters[0].Name);
            Assert.Equal(1, snapshot.Renames.Count);
            Assert.Equal(r2, snapshot.Renames[0]);
        });

        // ---------------- Sessões longas ----------------

        r.Test("Retenção: benchmarks mantêm 10 registros por teste", () =>
        {
            var start = new DateTime(2026, 11, 1);
            var items = new List<(DateTime Date, string Test, double Score)>();
            for (int i = 0; i < 25; i++) items.Add((start.AddMinutes(i), "oc", i));
            for (int i = 0; i < 12; i++) items.Add((start.AddMinutes(i), "gpu", i));
            var kept = Retention.CapBenchRecords(items, x => x.Test, x => x.Date);
            Assert.Equal(10, kept.Count(x => x.Test == "oc"));
            Assert.Equal(10, kept.Count(x => x.Test == "gpu"));
            Assert.Equal(24.0, kept.First(x => x.Test == "oc").Score);
            Assert.Equal(11.0, kept.First(x => x.Test == "gpu").Score);
            Assert.True(kept[0].Date >= kept[^1].Date);
        });

        r.Test("Retenção: cache expirado sai antes do teto por idade", () =>
        {
            var now = new DateTime(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);
            var cache = new Dictionary<string, DateTime>
            {
                ["expirado"] = now.AddDays(-8),
                ["antigo"] = now.AddDays(-6),
                ["recente"] = now.AddHours(-1)
            };
            int removed = Retention.PruneExpired(cache, v => v, now, TimeSpan.FromDays(7), 1);
            Assert.Equal(2, removed); // vencido sai primeiro; o mais antigo dos válidos sai depois
            Assert.Equal(1, cache.Count);
            Assert.False(cache.ContainsKey("expirado"));
            Assert.False(cache.ContainsKey("antigo"));
            Assert.True(cache.ContainsKey("recente"));
        });

        r.Test("Retenção: PID parado há 5 min é podado, ativo continua", () =>
        {
            long now = 100_000;
            var lastSeen = new Dictionary<int, long> { [1] = 90_000, [2] = 99_500 };
            var presents = new Dictionary<int, Queue<double>>
            {
                [1] = new(new double[] { 1 }),
                [2] = new(new double[] { 2 })
            };
            int removed = Retention.PruneStalePids(lastSeen, presents, now, 10_000);
            Assert.Equal(1, removed);
            Assert.False(lastSeen.ContainsKey(1));
            Assert.False(presents.ContainsKey(1));
            Assert.True(lastSeen.ContainsKey(2));
            Assert.True(presents.ContainsKey(2));
        });

        r.Test("Retenção: lista visual corta as linhas mais antigas", () =>
        {
            var lines = new List<int> { 1, 2, 3, 4, 5 };
            Retention.Trim(lines, 3);
            Assert.Equal(3, lines.Count);
            Assert.Equal(3, lines[0]);
            Assert.Equal(5, lines[^1]);
        });

        r.Test("Retenção: rotação do log termina no arquivo ativo", () =>
        {
            var steps = Retention.RotationSteps("erros.log", 3);
            Assert.Equal(3, steps.Count);
            Assert.Equal(("erros.log.2", "erros.log.3"), steps[0]);
            Assert.Equal(("erros.log.1", "erros.log.2"), steps[1]);
            Assert.Equal(("erros.log", "erros.log.1"), steps[2]);
        });

        r.Test("Retenção: instaladores mantêm o mais recente de cada fabricante", () =>
        {
            var now = new DateTime(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);
            var files = new[]
            {
                (@"C:\temp\nvidia-novo.exe", "NVIDIA", now.AddDays(-1), 100L),
                (@"C:\temp\nvidia-antigo.exe", "NVIDIA", now.AddDays(-40), 100L),
                (@"C:\temp\amd-novo.exe", "AMD", now.AddDays(-2), 100L),
                (@"C:\temp\amd-antigo.exe", "AMD", now.AddDays(-40), 100L),
                (@"C:\temp\outro-antigo.exe", "outros", now.AddDays(-60), 100L)
            };
            var remove = Retention.SelectDriverInstallersToDelete(files, now, TimeSpan.FromDays(30), 1);
            Assert.Equal(3, remove.Count);
            Assert.False(remove.Contains(@"C:\temp\nvidia-novo.exe"));
            Assert.False(remove.Contains(@"C:\temp\amd-novo.exe"));
            Assert.True(remove.Contains(@"C:\temp\nvidia-antigo.exe"));
            Assert.True(remove.Contains(@"C:\temp\amd-antigo.exe"));
            Assert.True(remove.Contains(@"C:\temp\outro-antigo.exe"));
        });

        r.Test("Retenção: instalador em execução nunca é apagado", () =>
        {
            var now = new DateTime(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);
            var files = new[]
            {
                (@"C:\temp\em-uso.exe", "NVIDIA", now.AddDays(-90), 100L),
                (@"C:\temp\parado.exe", "NVIDIA", now.AddDays(-90), 100L)
            };
            var active = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"C:\temp\em-uso.exe" };
            var remove = Retention.SelectDriverInstallersToDelete(files, now, TimeSpan.FromDays(30), 1, active);
            Assert.Equal(1, remove.Count);
            Assert.Equal(@"C:\temp\parado.exe", remove[0]);
        });

        r.Test("Layout: janela cabe na area util de notebook 1366x768", () =>
        {
            // Area util ~1366x728 depois da barra de tarefas; 1320x840 nao caberia.
            var (w, h, left, top) = CoreLogic.FitWindowToWorkArea(1320, 840, 1120, 660, 0, 0, 1366, 728);
            Assert.Equal(1320, w);
            Assert.Equal(728, h);
            Assert.Equal(23, left);
            Assert.Equal(0, top);
        });

        r.Test("Layout: minimos tambem respeitam a area util", () =>
        {
            // Tela 1024x600 a 125% de DPI deixa ~819x460 DIPs: os minimos do XAML nao podem vencer.
            var (w, h, left, top) = CoreLogic.FitWindowToWorkArea(1320, 840, 1120, 660, 0, 0, 819, 460);
            Assert.Equal(819, w);
            Assert.Equal(460, h);
            Assert.Equal(0, left);
            Assert.Equal(0, top);
        });

        r.Test("Layout: tela grande mantem o tamanho original", () =>
        {
            var (w, h, left, top) = CoreLogic.FitWindowToWorkArea(1320, 840, 1120, 660, 0, 0, 2560, 1400);
            Assert.Equal(1320, w);
            Assert.Equal(840, h);
            Assert.Equal(620, left);
            Assert.Equal(280, top);
        });

        r.Test("Retenção: quarentenas guardam só as mais recentes", () =>
        {
            var files = new[]
            {
                @"settings.json.invalid.20261120-120000",
                @"settings.json.invalid.20261121-120000",
                @"settings.json.invalid.20261122-120000",
                @"settings.json.invalid.20261123-120000",
                @"settings.json.invalid.20261124-120000"
            };
            var remove = Retention.SelectQuarantinesToDelete(files, 3);
            Assert.Equal(2, remove.Count);
            Assert.False(remove.Contains(@"settings.json.invalid.20261124-120000"));
            Assert.True(remove.Contains(@"settings.json.invalid.20261120-120000"));
        });

        r.Test("Atalho Drivers: abre Corrigir erros em Dispositivos", () =>
        {
            Assert.Equal("Dispositivos", CoreLogic.RepairDevicesCategory);
            Assert.Equal("NavRepair", CoreLogic.NavNameForPage("PageRepair"));
            Assert.Equal("NavDriver", CoreLogic.NavNameForPage("PageDriver"));
        });

        r.Test("Otimizacoes: catalogo nao repete IDs", () =>
        {
            var ids = CoreLogic.OptimizationAdditions.Select(t => t.Id).ToList();
            Assert.Equal(ids.Count, ids.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Equal(24, ids.Count);
        });

        r.Test("Otimizacoes: todos os alvos passam pela barreira", () =>
        {
            foreach (var t in CoreLogic.OptimizationAdditions)
                foreach (var v in t.Values)
                    Assert.True(CoreLogic.IsOptimizationPathAllowed(v.Hive, v.Path), t.Id + " -> " + v.Path);
        });

        r.Test("Otimizacoes: valores nao repetem chave de backup", () =>
        {
            var keys = CoreLogic.OptimizationAdditions
                .SelectMany(t => t.Values.Select((v, i) => t.Id + "." + i + "." + v.Name))
                .ToList();
            Assert.Equal(keys.Count, keys.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        });

        r.Test("Otimizacoes: nenhum alvo de registry repetido entre ajustes", () =>
        {
            var keys = CoreLogic.OptimizationAdditions
                .SelectMany(t => t.Values.Select(v => v.Hive + "|" + v.Path + "|" + v.Name))
                .ToList();
            Assert.Equal(keys.Count, keys.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        });

        r.Test("Otimizacoes: Game Bar e MMCSS entram como Sistema", () =>
        {
            foreach (string id in new[] { "game_dvr_off", "gamebar_overlay_off", "mmcss_games_priority" })
            {
                var tweak = CoreLogic.OptimizationAdditions.Single(t => t.Id == id);
                Assert.Equal("Sistema", tweak.Category);
                Assert.True(tweak.Values.Count >= 3, id);
                Assert.False(CoreLogic.MaxPerfOnlyTweakIds.Contains(id), id);
                Assert.False(CoreLogic.IsBatterySaverTweak(id), id);
            }
            var games = CoreLogic.OptimizationAdditions.Single(t => t.Id == "mmcss_games_priority");
            Assert.True(games.Values.Any(v => v.Path.EndsWith(@"\Tasks\Games", StringComparison.OrdinalIgnoreCase)));
        });

        r.Test("Otimizacoes: valores ligados e desligados tem tipo conhecido", () =>
        {
            foreach (var t in CoreLogic.OptimizationAdditions)
                foreach (var v in t.Values)
                {
                    Assert.True(v.On is int or string, t.Id + " -> " + v.Name);
                    Assert.True(v.Off is null or int or string, t.Id + " -> " + v.Name);
                }
        });

        r.Test("Otimizacoes: nada muda os presets atuais", () =>
        {
            foreach (var t in CoreLogic.OptimizationAdditions)
            {
                Assert.False(CoreLogic.MaxPerfOnlyTweakIds.Contains(t.Id), t.Id);
                Assert.False(CoreLogic.IsBatterySaverTweak(t.Id), t.Id);
                Assert.Equal("Sistema", t.Category);
            }
        });

        r.Test("Entrada: mouse 1:1 e Teclas de Aderência", () =>
        {
            var mouse = CoreLogic.OptimizationAdditions.Single(t => t.Id == "mouse_no_accel");
            Assert.Equal("Sistema", mouse.Category);
            Assert.Equal(3, mouse.Values.Count);
            Assert.True(mouse.Values.All(v => v.Hive == "HKCU" && v.Path == @"Control Panel\Mouse"));
            Assert.True(mouse.Values.All(v => (string)v.On == "0"));
            var keys = CoreLogic.OptimizationAdditions.Single(t => t.Id == "sticky_keys_off");
            Assert.Equal("Sistema", keys.Category);
            Assert.Equal(@"Control Panel\Accessibility\StickyKeys", keys.Values[0].Path);
            Assert.Equal("506", (string)keys.Values[0].On);
            Assert.Equal("62", (string)keys.Values[0].Off!);
        });

        r.Test("Entrada: Teclas de Alternancia", () =>
        {
            var keys = CoreLogic.OptimizationAdditions.Single(t => t.Id == "toggle_keys_off");
            Assert.Equal("Sistema", keys.Category);
            Assert.Equal(1, keys.Values.Count);
            var v = keys.Values[0];
            Assert.Equal("HKCU", v.Hive);
            Assert.Equal(@"Control Panel\Accessibility\ToggleKeys", v.Path);
            Assert.Equal("Flags", v.Name);
            Assert.Equal("58", (string)v.On);
            Assert.Equal("62", (string)v.Off!);
        });

        r.Test("Privacidade: relatorio de erro do Windows", () =>
        {
            var wer = CoreLogic.OptimizationAdditions.Single(t => t.Id == "wer_off");
            Assert.Equal("Sistema", wer.Category);
            Assert.Equal(2, wer.Values.Count);
            Assert.Equal(1, wer.Values.Count(v => v.Hive == "HKLM" &&
                v.Path == @"SOFTWARE\Microsoft\Windows\Windows Error Reporting" &&
                v.Name == "Disabled" && (int)v.On == 1 && (int)v.Off! == 0));
            Assert.Equal(1, wer.Values.Count(v => v.Hive == "HKLM" &&
                v.Path == @"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting" &&
                v.Name == "Disabled" && (int)v.On == 1 && (int)v.Off! == 0));
        });

        r.Test("Alvo: aceita HKCU e HKLM", () =>
        {
            Assert.True(CoreLogic.IsOptimizationPathAllowed("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"));
            Assert.True(CoreLogic.IsOptimizationPathAllowed("hklm", @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI"));
        });

        r.Test("Alvo: recusa hive desconhecido ou caminho vazio", () =>
        {
            Assert.False(CoreLogic.IsOptimizationPathAllowed("HKU", @"Software\Teste"));
            Assert.False(CoreLogic.IsOptimizationPathAllowed("HKCU", "  "));
        });

        r.Test("Alvo: recusa seguranca, boot e Windows Update", () =>
        {
            Assert.False(CoreLogic.IsOptimizationPathAllowed("HKLM", @"SYSTEM\CurrentControlSet\Services\WinDefend"));
            Assert.False(CoreLogic.IsOptimizationPathAllowed("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU"));
            Assert.False(CoreLogic.IsOptimizationPathAllowed("HKLM", @"SYSTEM\CurrentControlSet\Control\DeviceGuard"));
            Assert.False(CoreLogic.IsOptimizationPathAllowed("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System\EnableLUA"));
        });

        r.Test("Layout: colunas das listas por largura", () =>
        {
            Assert.Equal(1, CoreLogic.TweakColumnsForWidth(0, false));
            Assert.Equal(1, CoreLogic.TweakColumnsForWidth(double.NaN, false));
            Assert.Equal(1, CoreLogic.TweakColumnsForWidth(900, false));
            Assert.Equal(2, CoreLogic.TweakColumnsForWidth(1248, false));
            Assert.Equal(3, CoreLogic.TweakColumnsForWidth(1528, false));
        });

        r.Test("Layout: modo compacto cabe mais colunas", () =>
        {
            Assert.Equal(2, CoreLogic.TweakColumnsForWidth(800, true));
            Assert.Equal(3, CoreLogic.TweakColumnsForWidth(1248, true));
            Assert.Equal(4, CoreLogic.TweakColumnsForWidth(1528, true));
        });

        r.Test("Filtro rapido: busca por titulo sem acento e sem caixa", () =>
        {
            Assert.True(CoreLogic.TweakMatchesSearch(null, "Mouse sem aceleracao", "efeito"));
            Assert.True(CoreLogic.TweakMatchesSearch("   ", "qualquer"));
            Assert.True(CoreLogic.TweakMatchesSearch("GAME", "Sem Game DVR", "grava"));
            Assert.True(CoreLogic.TweakMatchesSearch("game dvr", "Sem Game DVR"));
            Assert.False(CoreLogic.TweakMatchesSearch("inexistente", "Sem Game DVR", "grava"));
        });

        r.Test("Filtro rapido: acentos sao ignorados nos dois sentidos", () =>
        {
            Assert.True(CoreLogic.TweakMatchesSearch("Alternancia", "Sem aviso de Teclas de Alternância"));
            Assert.True(CoreLogic.TweakMatchesSearch("Alternância", "Sem aviso de Teclas de Alternancia"));
            Assert.True(CoreLogic.TweakMatchesSearch("GRAVACAO", "gravação em segundo plano"));
            Assert.False(CoreLogic.TweakMatchesSearch("Alternância", "Teclas de Aderência"));
        });

        r.Test("Filtro rapido: contador e estado sem resultados", () =>
        {
            Assert.Equal("34 ajustes \u00B7 2 programas", CoreLogic.TweakFilterStatusText(34, 2, false));
            Assert.Equal("1 resultado", CoreLogic.TweakFilterStatusText(1, 0, true));
            Assert.Equal("3 resultados", CoreLogic.TweakFilterStatusText(1, 2, true));
            Assert.Equal("0 resultados \u00B7 limpe a busca", CoreLogic.TweakFilterStatusText(0, 0, true));
        });

        r.Test("Filtro rapido: nenhum alvo de registry na busca", () =>
        {
            bool hit = CoreLogic.TweakMatchesSearch("AllowGameDVR", "Desativar Game DVR", "gravação");
            Assert.False(hit);
        });

        r.Test("Relatorio: chaves de backup por ajuste e valores legiveis", () =>
        {
            var backup = new Dictionary<string, string?>
            {
                ["gamedvr.a"] = "D:0",
                ["gamedvr.b"] = "S:1",
                ["wer_off"] = "<ausente>",
                ["outro"] = "42",
                ["POWER"] = null
            };
            string keys = string.Join(",", CoreLogic.TweakBackupKeysFor("gamedvr", backup.Keys));
            Assert.Equal("gamedvr.a,gamedvr.b", keys);
            Assert.Equal("1", CoreLogic.TweakBackupKeysFor("wer_off", backup.Keys).Count().ToString());
            Assert.Equal("0", CoreLogic.FormatBackupValue("D:0"));
            Assert.Equal("1", CoreLogic.FormatBackupValue("S:1"));
            Assert.Equal("não existia", CoreLogic.FormatBackupValue("<ausente>"));
            Assert.Equal("(vazio)", CoreLogic.FormatBackupValue(null));
        });

        r.Test("Pacote local: nome de pasta rigoroso", () =>
        {
            Assert.True(CoreLogic.TryVersionFromPackageFolder("PurgeX-v0.56.0", out string tag));
            Assert.Equal("0.56.0", tag);
            Assert.True(CoreLogic.TryVersionFromPackageFolder("purgex-v0.23.1", out tag));
            Assert.Equal("0.23.1", tag);
            Assert.False(CoreLogic.TryVersionFromPackageFolder("PurgeX-v0.56.0-old", out _));
            Assert.False(CoreLogic.TryVersionFromPackageFolder("PurgeX-0.56.0", out _));
        });

        r.Test("Pacote local: escolhe o mais novo que tem executavel", () =>
        {
            string root = Path.Combine(Path.GetTempPath(), "purgex-pkg-" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (string name in new[] { "PurgeX-v0.55.0", "PurgeX-v0.57.0", "PurgeX-v0.58.0-sem-exe" })
                {
                    string dir = Path.Combine(root, name);
                    Directory.CreateDirectory(dir);
                    if (!name.Contains("sem-exe")) File.WriteAllText(Path.Combine(dir, "PurgeX.exe"), "x");
                }
                var found = CoreLogic.BestLocalPackage(root, "0.56.0");
                Assert.True(found is not null);
                Assert.Equal("0.57.0", found!.Tag);
                Assert.False(CoreLogic.BestLocalPackage(root, "0.58.0") is not null);
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        });

        r.Test("Pacote local: descobre a raiz subindo diretorios", () =>
        {
            string root = Path.Combine(Path.GetTempPath(), "purgex-root-" + Guid.NewGuid().ToString("N"));
            try
            {
                string pkg = Path.Combine(root, "PurgeX-para-mim", "PurgeX-v0.99.0");
                Directory.CreateDirectory(pkg);
                File.WriteAllText(Path.Combine(pkg, "PurgeX.exe"), "x");
                string start = Path.Combine(root, "bin", "Release", "net8.0-windows");
                string? found = CoreLogic.FindPackagesRoot(start);
                Assert.True(found is not null);
                Assert.Equal(Path.Combine(root, "PurgeX-para-mim"), found!);
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        });

        r.Test("Pacote local: SHA-256 confere e rejeita divergencia", () =>
        {
            string dir = Path.Combine(Path.GetTempPath(), "purgex-hash-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                string exe = Path.Combine(dir, "PurgeX.exe");
                string hashFile = Path.Combine(dir, "SHA256.txt");
                File.WriteAllText(exe, "conteudo de teste");
                string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(exe)));
                File.WriteAllText(hashFile, hash.ToLowerInvariant() + "  PurgeX.exe");
                Assert.True(LocalUpdateService.VerifySha256(exe, hashFile));
                File.WriteAllText(hashFile, new string('0', 64) + "  PurgeX.exe");
                Assert.False(LocalUpdateService.VerifySha256(exe, hashFile));
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        });

        r.Test("Pacote local: assinatura recusada zera HashVerified", () =>
        {
            string root = Path.Combine(Path.GetTempPath(), "purgex-assinatura-" + Guid.NewGuid().ToString("N"));
            try
            {
                string dir = Path.Combine(root, "PurgeX-v0.99.0");
                Directory.CreateDirectory(dir);
                string exe = Path.Combine(dir, "PurgeX.exe");
                File.WriteAllText(exe, "conteudo de teste");
                string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(exe)));
                File.WriteAllText(Path.Combine(dir, "SHA256.txt"), hash.ToLowerInvariant() + "  PurgeX.exe");

                LocalUpdateService.SignatureVerifierOverride = _ => false;
                var result = LocalUpdateService.Scan(root, "0.0.0");
                Assert.False(result.HashVerified);
                Assert.True(result.Message.Contains("assinatura digital não é válida"), result.Message);
            }
            finally
            {
                LocalUpdateService.SignatureVerifierOverride = null;
                try { Directory.Delete(root, true); } catch { }
            }
        });

        r.Test("Pacote local: assinatura aceita mantém HashVerified", () =>
        {
            string root = Path.Combine(Path.GetTempPath(), "purgex-assinatura-" + Guid.NewGuid().ToString("N"));
            try
            {
                string dir = Path.Combine(root, "PurgeX-v0.99.0");
                Directory.CreateDirectory(dir);
                string exe = Path.Combine(dir, "PurgeX.exe");
                File.WriteAllText(exe, "conteudo de teste");
                string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(exe)));
                File.WriteAllText(Path.Combine(dir, "SHA256.txt"), hash.ToLowerInvariant() + "  PurgeX.exe");

                LocalUpdateService.SignatureVerifierOverride = _ => true;
                var result = LocalUpdateService.Scan(root, "0.0.0");
                Assert.True(result.HashVerified);
                Assert.True(result.Message.Contains("assinatura válida"), result.Message);
            }
            finally
            {
                LocalUpdateService.SignatureVerifierOverride = null;
                try { Directory.Delete(root, true); } catch { }
            }
        });

        r.Test("Reparo: previa descreve servico, adaptador e pasta", () =>
        {
            string from = @"C:\Windows\SoftwareDistribution";
            var snapshot = new RepairSnapshot
            {
                Services = { new RepairServiceState("Spooler", "AUTO_START", "RUNNING") },
                Adapters = { new RepairAdapterState("Wi-Fi", @"PCI\VEN_1111", true) },
                Renames = { new RepairRename(from, from + ".purgex-1") }
            };
            string text = string.Join("\n", RepairLogic.RevertPreviewLines(snapshot));
            Assert.True(text.Contains("Spooler") && text.Contains("automática") && text.Contains("iniciar"));
            Assert.True(text.Contains("Wi-Fi") && text.Contains("ativar"));
            Assert.True(text.Contains("SoftwareDistribution") && text.Contains("→"));
            Assert.Equal(1, snapshot.Services.Count);
            Assert.Equal(1, snapshot.Adapters.Count);
            Assert.Equal(1, snapshot.Renames.Count);
        });

        r.Test("Reparo: previa marca entradas invalidas sem alterar a snapshot", () =>
        {
            var snapshot = new RepairSnapshot
            {
                Services = { new RepairServiceState("bad name", "???", "RUNNING") },
                Adapters = { new RepairAdapterState("Wi-Fi", "??", false) },
                Renames = { new RepairRename("relativa", "outra") }
            };
            string text = string.Join("\n", RepairLogic.RevertPreviewLines(snapshot));
            Assert.True(text.Contains("inválido") && text.Contains("será ignorado e removido"));
            Assert.Equal(3, RepairLogic.RevertPreviewLines(snapshot).Count);
            Assert.Equal(1, snapshot.Services.Count);
        });

        r.Test("Iniciante: preset curado sem duplicatas nem ajustes inseguros", () =>
        {
            Assert.Equal(0, CoreLogic.BeginnerPresetProblems(CoreLogic.OptimizationAdditions).Count);
            Assert.Equal(CoreLogic.BeginnerPresetIds.Length,
                         CoreLogic.BeginnerPresetIds.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        });

        r.Test("Iniciante: preset nao inclui energia, BIOS, rede ou seguranca", () =>
        {
            foreach (string id in new[] { "hags", "power", "power_throttling_off", "hiberboot_off",
                                          "network_throttle_off", "wer_off", "telemetry",
                                          "compactos", "hibernation", "mmcss_games_priority" })
                Assert.False(CoreLogic.BeginnerPresetIds.Contains(id, StringComparer.OrdinalIgnoreCase), id);
        });

        r.Test("Iniciante: ajustes declarativos do preset sao somente HKCU", () =>
        {
            foreach (var spec in CoreLogic.OptimizationAdditions
                         .Where(t => CoreLogic.BeginnerPresetIds.Contains(t.Id, StringComparer.OrdinalIgnoreCase)))
                Assert.True(CoreLogic.IsBeginnerSafeSpec(spec), spec.Id);
        });

        r.Test("Iniciante: aviso de hardware com plural correto", () =>
        {
            string one = CoreLogic.BeginnerHardwareWarning(1);
            string many = CoreLogic.BeginnerHardwareWarning(3);
            Assert.True(one.Contains("1 aviso de hardware"), one);
            Assert.False(one.Contains("aviso(s)"), one);
            Assert.True(many.Contains("3 avisos de hardware"), many);
            Assert.False(many.Contains("aviso(s)"), many);
        });

        r.Test("Iniciante: proximo passo prioriza hardware, RAM, disco e benchmark", () =>
        {
            const long gb = 1073741824L;
            string Step(int pending, long total, long avail, double? disk, int bench, bool preset)
                => CoreLogic.BeginnerNextStep(pending, total, avail, disk, bench, preset);

            // RAM com menos de 10% livre vem primeiro, mesmo com avisos de hardware.
            Assert.True(Step(2, 100 * gb, 8 * gb, 5, 3, true).Contains("Limpeza"));
            // Depois vem o disco C com menos de 15 GB livres.
            Assert.True(Step(2, 100 * gb, 50 * gb, 12, 3, true).Contains("Discos"));
            // Só então os avisos de hardware, com plural correto.
            Assert.True(Step(2, 100 * gb, 50 * gb, 50, 0, false).Contains("2 avisos de hardware"));
            // Sem avisos: texto antes do preset, benchmark depois dele.
            Assert.True(Step(0, 100 * gb, 50 * gb, 50, 0, false).Contains("OTIMIZAR COM ESTE PERFIL"));
            Assert.True(Step(0, 100 * gb, 50 * gb, 50, 0, true).Contains("benchmark"));
            // Tudo pronto.
            Assert.True(Step(0, 100 * gb, 50 * gb, 50, 1, true).Contains("Tudo em ordem"));
            // Limites nao disparam aviso; sem leitura de RAM tambem nao inventa um.
            Assert.True(Step(0, 100 * gb, 10 * gb, 15, 0, false).Contains("OTIMIZAR COM ESTE PERFIL"));
            Assert.True(Step(0, 0, 0, null, 0, false).Contains("OTIMIZAR COM ESTE PERFIL"));
        });

        r.Test("Iniciante: tom dos indicadores por estado", () =>
        {
            Assert.Equal(CoreLogic.DashIndicatorTone.Unavailable,
                         CoreLogic.BeginnerIndicatorTone(false, true));
            Assert.Equal(CoreLogic.DashIndicatorTone.Alert,
                         CoreLogic.BeginnerIndicatorTone(true, true));
            Assert.Equal(CoreLogic.DashIndicatorTone.Normal,
                         CoreLogic.BeginnerIndicatorTone(true, false));
        });

        r.Test("Iniciante: selo do cartao reflete o preset", () =>
        {
            Assert.Equal("comece aqui", CoreLogic.BeginnerBadgeText(true, true, false));
            Assert.Equal("simples", CoreLogic.BeginnerBadgeText(true, false, false));
            Assert.Equal("otimizado", CoreLogic.BeginnerBadgeText(true, true, true));
            Assert.Equal("acesso liberado", CoreLogic.BeginnerBadgeText(false, false, false));
        });

        r.Test("Dashboard: resumo de minimo, media e maximo", () =>
        {
            string stats = CoreLogic.RangeStatsText(new double?[] { 40, 50, null, 60 }, " °C");
            Assert.True(stats.Contains("mín 40"), stats);
            Assert.True(stats.Contains("média 50"), stats);
            Assert.True(stats.Contains("máx 60"), stats);
            Assert.True(stats.Contains("3 amostras"), stats);
            Assert.True(CoreLogic.RangeStatsText(new double?[] { 40 }, " °C").Contains("coletando"));
            // Sensores podem entregar NaN/Infinity: não podem corromper o resumo.
            string sane = CoreLogic.RangeStatsText(new double?[] { 40, double.NaN, 50, double.PositiveInfinity, 60 }, " °C");
            Assert.True(sane.Contains("mín 40"), sane);
            Assert.True(sane.Contains("média 50"), sane);
            Assert.True(sane.Contains("máx 60"), sane);
            Assert.True(sane.Contains("3 amostras"), sane);
        });

        r.Test("Licença: relógio atrasado não volta no tempo", () =>
        {
            var agora = new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
            var visto = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
            Assert.Equal(visto, LicenseRules.EffectiveUtc(agora, visto));
        });

        r.Test("Licença: relógio adianto usa a hora real", () =>
        {
            var agora = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);
            var visto = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
            Assert.Equal(agora, LicenseRules.EffectiveUtc(agora, visto));
        });

        r.Test("Licença: sem leitura anterior usa a hora real", () =>
        {
            var agora = new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
            Assert.Equal(agora, LicenseRules.EffectiveUtc(agora, null));
        });

        r.Test("Licença: dias restantes arredondam para cima", () =>
        {
            var agora = new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
            Assert.Equal(3, LicenseRules.RemainingDays(agora.AddDays(2.5), agora));
            Assert.Equal(1, LicenseRules.RemainingDays(agora.AddHours(2), agora));
        });

        r.Test("Licença: chave vencida nunca devolve dias negativos", () =>
        {
            var agora = new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
            Assert.Equal(0, LicenseRules.RemainingDays(agora.AddDays(-5), agora));
        });

        r.Test("Licença: aviso mostra a data e os dias restantes", () =>
        {
            var agora = new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
            string texto = LicenseRules.StatusMessage("Cliente", agora.AddDays(4), agora);
            Assert.True(texto.Contains("Cliente"), texto);
            Assert.True(texto.Contains("30/11/2026"), texto);
            Assert.True(texto.Contains("4 dia(s)"), texto);
        });

        r.Test("Licença: chave no limite da validade não mostra dias positivos", () =>
        {
            var agora = new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
            string texto = LicenseRules.StatusMessage("Cliente", agora, agora);
            Assert.True(texto.Contains("vence hoje"), texto);
            Assert.False(texto.Contains("dia(s)"), texto);
        });

        r.Test("Licença: chave perpétua não mostra dias", () =>
        {
            var agora = new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
            string texto = LicenseRules.StatusMessage("Srpapai", null, agora);
            Assert.True(texto.Contains("perpétua"), texto);
            Assert.False(texto.Contains("dia(s)"), texto);
        });

        r.Test("Licença: hora do servidor vence a hora local", () =>
        {
            var agora = new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
            var servidor = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
            Assert.Equal(servidor, LicenseRules.EffectiveUtc(agora, null, servidor));
        });

        r.Test("Licença: hora local vence quando o servidor nao informa nada", () =>
        {
            var agora = new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
            var visto = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
            Assert.Equal(visto, LicenseRules.EffectiveUtc(agora, visto, null));
        });

        r.Test("Licença: graça offline expira no limite", () =>
        {
            var agora = new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
            Assert.False(LicenseRules.GraceExpired(agora, agora.AddMinutes(1)));
            Assert.True(LicenseRules.GraceExpired(agora, agora));
            Assert.False(LicenseRules.GraceExpired(agora, null));
        });

        r.Test("Licença: validade do ticket também limita o offline", () =>
        {
            var agora = new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
            Assert.True(LicenseRules.TicketExpired(agora, agora.AddDays(-1)));
            Assert.True(LicenseRules.TicketExpired(agora, agora));
            Assert.False(LicenseRules.TicketExpired(agora, agora.AddDays(1)));
            Assert.False(LicenseRules.TicketExpired(agora, null));
        });

        r.Test("Licença: motivo de falha do servidor não vira offline", () =>
        {
            Assert.Equal("rate_limited", LicenseRules.ServerFailureReason(429, null));
            Assert.Equal("service_unavailable", LicenseRules.ServerFailureReason(503, null));
            Assert.Equal("service_unavailable", LicenseRules.ServerFailureReason(502, ""));
            Assert.Equal("revoked", LicenseRules.ServerFailureReason(200, "revoked"));
        });

        r.Test("Licença: intervalo de contagem de uso e 15 minutos", () =>
            Assert.Equal(TimeSpan.FromMinutes(15), LicenseRules.UsageCountInterval));

        r.Test("Licença: mensagens dos motivos do servidor", () =>
        {
            Assert.True(LicenseRules.ReasonMessage("revoked").Contains("revogada"));
            Assert.True(LicenseRules.ReasonMessage("machine_mismatch").Contains("outro computador"));
            Assert.True(LicenseRules.ReasonMessage("activation_limit").Contains("outra máquina"));
            Assert.True(LicenseRules.ReasonMessage("rate_limited").Contains("Muitas tentativas"));
            Assert.True(LicenseRules.ReasonMessage("server_unavailable").Contains("indisponível"));
            Assert.True(LicenseRules.ReasonMessage("offline_unreachable").Contains("Sem conexão"));
            Assert.True(LicenseRules.ReasonMessage("qualquer").Contains("validar"));
        });

        r.Test("Licença: mensagem de ativação mantém os dias restantes", () =>
        {
            var agora = new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
            string texto = LicenseRules.ActivatedMessage("Cliente", agora.AddDays(3), agora);
            Assert.True(texto.StartsWith("Ativado!"), texto);
            Assert.True(texto.Contains("3 dia(s)"), texto);
        });

        r.Test("Suporte: relatório sanitiza máquina, perfil, chave e link", () =>
        {
            string report = SupportReport.Build("0.70.0", "Windows", "PageClean", "nenhuma nesta sessão",
                "falha em PX-1234: https://site.invalid/a C:\\Users\\Maria\\arquivo.txt");
            Assert.True(report.Contains("Versão: 0.70.0"), report);
            Assert.True(report.Contains("[identificador]"), report);
            Assert.True(report.Contains("[link]"), report);
            Assert.True(report.Contains("[perfil]"), report);
            Assert.True(!report.Contains("Maria"), report);
        });

        r.Test("Suporte: quadros de stack trace são descartados", () =>
        {
            string report = SupportReport.Build("0.70.0", "Windows", "PageDash", "PageRepair",
                "não foi possível ler\nat PurgeX.Foo(Bar)\ndetalhe curto");
            Assert.True(!report.Contains("PurgeX.Foo"), report);
            Assert.True(report.Contains("não foi possível ler detalhe curto"), report);
        });

        r.Test("Suporte: resultado longo é limitado", () =>
        {
            string report = SupportReport.Build("0.70.0", "Windows", "PageDash", "nenhuma nesta sessão",
                new string('x', 400));
            Assert.True(report.Length < 500, report.Length.ToString());
            Assert.True(report.Contains("..."), report);
        });

        r.Test("Suporte: sem resultado aparece texto neutro", () =>
        {
            string report = SupportReport.Build("0.70.0", "Windows", "PageDash", "nenhuma nesta sessão", "");
            Assert.True(report.Contains("Último resultado: nenhum nesta sessão"), report);
        });

        r.Test("Licença (fluxo): override de validação é usado", () =>
        {
            try
            {
                bool chamado = false;
                LicenseService.ValidatorOverride = (code, machineId) =>
                {
                    chamado = true;
                    Assert.Equal("chave-teste", code);
                    Assert.Equal("PX-TESTE", machineId);
                    return Task.FromResult<OnlineLicenseResult?>(new OnlineLicenseResult(
                        true, "", null, null, DateTime.UtcNow, "", LicenseValidationOutcome.Ok));
                };

                var result = LicenseService.ValidateAsync("chave-teste", "PX-TESTE").GetAwaiter().GetResult();
                Assert.True(chamado, "o override não foi chamado");
                Assert.True(result is not null, "o override deve devolver resultado");
                Assert.True(result!.Ok, "Ok deveria ser verdadeiro");
                Assert.Equal(LicenseValidationOutcome.Ok, result.Outcome);
            }
            finally { LicenseService.ValidatorOverride = null; }
        });

        r.Test("Licença (fluxo): recusa do servidor", () =>
        {
            try
            {
                LicenseService.ValidatorOverride = (code, machineId) => Task.FromResult<OnlineLicenseResult?>(
                    new OnlineLicenseResult(false, "expired", null, null, DateTime.UtcNow, "",
                        LicenseValidationOutcome.Refused));

                var result = LicenseService.ValidateAsync("chave-teste", "PX-TESTE").GetAwaiter().GetResult();
                Assert.True(result is not null, "resposta esperada");
                Assert.Equal(LicenseValidationOutcome.Refused, result!.Outcome);
                Assert.False(result.Ok);
                Assert.True(LicenseRules.ReasonMessage(result.Reason).Contains("expirada"));
            }
            finally { LicenseService.ValidatorOverride = null; }
        });

        r.Test("Licença (fluxo): 429 / rate limit", () =>
        {
            try
            {
                LicenseService.ValidatorOverride = (code, machineId) => Task.FromResult<OnlineLicenseResult?>(
                    new OnlineLicenseResult(false, "rate_limited", null, null, DateTime.UtcNow, "",
                        LicenseValidationOutcome.ServerError));

                var result = LicenseService.ValidateAsync("chave-teste", "PX-TESTE").GetAwaiter().GetResult();
                Assert.True(result is not null, "resposta esperada");
                Assert.Equal(LicenseValidationOutcome.ServerError, result!.Outcome);
                Assert.Equal("rate_limited", LicenseRules.ServerFailureReason(429, null));
                Assert.True(LicenseRules.ReasonMessage(result.Reason).Contains("Muitas tentativas"));
            }
            finally { LicenseService.ValidatorOverride = null; }
        });

        r.Test("Licença (fluxo): sem resposta com ticket", () =>
        {
            try
            {
                LicenseService.ValidatorOverride = (code, machineId) => Task.FromResult<OnlineLicenseResult?>(
                    new OnlineLicenseResult(false, "offline_unreachable", null, null, DateTime.UtcNow,
                        "ticket-ficticio", LicenseValidationOutcome.Unreachable));

                var result = LicenseService.ValidateAsync("chave-teste", "PX-TESTE").GetAwaiter().GetResult();
                Assert.True(result is not null, "resposta esperada");
                Assert.Equal(LicenseValidationOutcome.Unreachable, result!.Outcome);
                Assert.Equal("ticket-ficticio", result.TicketText);
                Assert.True(LicenseRules.ReasonMessage(result.Reason).Contains("Sem conexão"));
            }
            finally { LicenseService.ValidatorOverride = null; }
        });

        r.Test("Licença (fluxo): revalidação detects falha após ativação", () =>
        {
            try
            {
                var respostas = new List<OnlineLicenseResult?>
                {
                    new OnlineLicenseResult(true, "", "Cliente", null, DateTime.UtcNow, "ticket-ficticio",
                        LicenseValidationOutcome.Ok),
                    new OnlineLicenseResult(false, "server_unavailable", null, null, DateTime.UtcNow, "",
                        LicenseValidationOutcome.ServerError)
                };
                int indice = 0;
                LicenseService.ValidatorOverride = (code, machineId) =>
                    Task.FromResult(respostas[Math.Min(indice++, respostas.Count - 1)]);

                var ativacao = LicenseService.ValidateAsync("chave-teste", "PX-TESTE").GetAwaiter().GetResult();
                var revalidacao = LicenseService.ValidateAsync("chave-teste", "PX-TESTE").GetAwaiter().GetResult();

                Assert.Equal(LicenseValidationOutcome.Ok, ativacao!.Outcome);
                Assert.Equal(LicenseValidationOutcome.ServerError, revalidacao!.Outcome);
            }
            finally { LicenseService.ValidatorOverride = null; }
        });

        r.Test("Licença (motivo): status 401 vira unauthorized", () =>
        {
            Assert.Equal("unauthorized", LicenseRules.ServerFailureReason(401, null));
            Assert.Equal("unauthorized", LicenseRules.ServerFailureReason(403, null));
        });

        r.Test("Licença (motivo): status 404 vira not_found", () =>
        {
            Assert.Equal("not_found", LicenseRules.ServerFailureReason(404, null));
        });

        r.Test("Licença (motivo): 502/503 viram service_unavailable e 500 upstream_error", () =>
        {
            Assert.Equal("service_unavailable", LicenseRules.ServerFailureReason(502, null));
            Assert.Equal("service_unavailable", LicenseRules.ServerFailureReason(503, null));
            Assert.Equal("upstream_error", LicenseRules.ServerFailureReason(500, null));
        });

        r.Test("Licença (motivo): reason do servidor em caixa alta é normalizado", () =>
        {
            Assert.Equal("expired", LicenseRules.ServerFailureReason(500, "  EXPIRED  "));
            Assert.True(LicenseRules.ReasonMessage("  EXPIRED  ").Contains("expirada"));
        });

        r.Test("Licença: abertura offline sem ticket não bloqueia chave local válida", () =>
        {
            var agora = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
            Assert.True(LicenseRules.OfflineWithoutTicketAllowsLocal(true));
            string texto = LicenseRules.StatusMessage("Cliente", agora.AddDays(5), agora) + " (offline)";
            Assert.True(texto.Contains("Cliente"), texto);
            Assert.True(texto.Contains("5 dia(s)"), texto);
            Assert.True(texto.Contains("(offline)"), texto);
        });

        r.Test("Licença: abertura offline com chave local inválida bloqueia", () =>
            Assert.False(LicenseRules.OfflineWithoutTicketAllowsLocal(false)));

        r.Test("Licença (regressão): ticket vencido com RSA local válida libera", () =>
            Assert.True(LicenseRules.OfflineAllowsLocal(true, true, true, true)));

        r.Test("Licença (regressão): ticket vencido sem RSA local válida bloqueia", () =>
            Assert.False(LicenseRules.OfflineAllowsLocal(false, true, true, true)));

        r.Test("Licença (regressão): sem ticket depende só da RSA local", () =>
        {
            Assert.True(LicenseRules.OfflineAllowsLocal(true, false, false, false));
            Assert.False(LicenseRules.OfflineAllowsLocal(false, false, false, false));
        });

        r.Test("Licença (regressão): 429 rate_limited libera, recusa explícita bloqueia", () =>
        {
            Assert.True(LicenseRules.FailOpenOnServerFailure(429, "rate_limited"));
            Assert.False(LicenseRules.FailOpenOnServerFailure(429, "revoked"));
        });

        r.Test("Licença (regressão): 502 sem reason libera, 403 mfa_required bloqueia", () =>
        {
            Assert.True(LicenseRules.FailOpenOnServerFailure(502, null));
            Assert.False(LicenseRules.FailOpenOnServerFailure(403, "mfa_required"));
        });

        r.Test("Licença (regressão): validade, graça e relógio efetivo com data fixa", () =>
        {
            var agora = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
            Assert.True(LicenseRules.TicketExpired(agora, agora.AddMinutes(-1)));
            Assert.False(LicenseRules.TicketExpired(agora, agora.AddMinutes(1)));
            Assert.True(LicenseRules.GraceExpired(agora, agora.AddDays(-1)));
            Assert.False(LicenseRules.GraceExpired(agora, agora.AddDays(1)));
            Assert.Equal(agora.AddDays(2), LicenseRules.EffectiveUtc(agora, agora.AddDays(2), agora.AddDays(1)));
        });

        r.Test("Licença (regressão): reason de rate_limited é amigável em português", () =>
            Assert.True(LicenseRules.ReasonMessage("rate_limited").Contains("Muitas tentativas")));

        r.Test("Otimizador (regressão): tela cheia exata cobre a work area", () =>
            Assert.True(OptimizationGeometry.CoversWorkArea(0, 0, 1920, 1080, 0, 0, 1920, 1080)));

        r.Test("Otimizador (regressão): janela pequena não cobre a work area", () =>
            Assert.False(OptimizationGeometry.CoversWorkArea(100, 100, 500, 400, 0, 0, 1920, 1080)));

        r.Test("Otimizador (regressão): rect físico convertido a 150% cobre a work area em DIPs", () =>
            Assert.True(OptimizationGeometry.CoversWorkArea(0, 0, 1280, 720, 0, 0, 1280, 720)));

        r.Test("Otimizador (regressão): rect 1920x1080 sem converter também passa (por isso converter)", () =>
            Assert.True(OptimizationGeometry.CoversWorkArea(0, 0, 1920, 1080, 0, 0, 1280, 720)));

        r.Test("Otimizador (regressão): margem inválida 0.9 cai para 0.05", () =>
        {
            Assert.True(OptimizationGeometry.CoversWorkArea(0, 0, 1920, 1080, 0, 0, 1920, 1080, 0.9));
            Assert.False(OptimizationGeometry.CoversWorkArea(200, 0, 1900, 1080, 0, 0, 1920, 1080, 0.9));
        });

        r.Test("Licença (regressão): 502 com revoked não libera", () =>
            Assert.False(LicenseRules.FailOpenOnServerFailure(502, "revoked")));

        r.Test("Licença (regressão): 503 com expired não libera", () =>
            Assert.False(LicenseRules.FailOpenOnServerFailure(503, "expired")));

        r.Test("Licença (regressão): 500 com machine_mismatch não libera", () =>
            Assert.False(LicenseRules.FailOpenOnServerFailure(500, "machine_mismatch")));

        r.Test("Licença (regressão): 502 com activation_limit não libera", () =>
            Assert.False(LicenseRules.FailOpenOnServerFailure(502, "activation_limit")));

        r.Test("Licença (regressão): 503 com invalid_signature não libera", () =>
            Assert.False(LicenseRules.FailOpenOnServerFailure(503, "invalid_signature")));

        r.Test("Licença (regressão): 502 e 429 sem reason continuam liberando", () =>
        {
            Assert.True(LicenseRules.FailOpenOnServerFailure(502, null));
            Assert.True(LicenseRules.FailOpenOnServerFailure(429, null));
        });

        r.Test("Tweak (regressão): IDs legados viram os canônicos da UI", () =>
        {
            Assert.Equal("gamedvr", CoreLogic.CanonicalTweakId("game_dvr_off"));
            Assert.Equal("mouse", CoreLogic.CanonicalTweakId("mouse_no_accel"));
        });

        r.Test("Tweak (regressão): IDs canônicos e desconhecidos passam intactos", () =>
        {
            Assert.Equal("gamedvr", CoreLogic.CanonicalTweakId("gamedvr"));
            Assert.Equal("mouse", CoreLogic.CanonicalTweakId("mouse"));
            Assert.Equal("outro", CoreLogic.CanonicalTweakId("outro"));
            Assert.Equal("", CoreLogic.CanonicalTweakId(null));
        });

        r.Test("Tweak (regressão): perfis embutidos não usam mais os IDs duplicados", () =>
        {
            var ids = CoreLogic.BeginnerPresetIds
                .Concat(CoreLogic.OptimizationProfiles.SelectMany(p => p.TweakIds)).ToList();
            Assert.False(ids.Contains("game_dvr_off", StringComparer.OrdinalIgnoreCase));
            Assert.False(ids.Contains("mouse_no_accel", StringComparer.OrdinalIgnoreCase));
            Assert.True(ids.Contains("gamedvr", StringComparer.OrdinalIgnoreCase));
            Assert.True(ids.Contains("mouse", StringComparer.OrdinalIgnoreCase));
        });

        r.Test("Tweak (regressão): perfis salvos com IDs legados viram ajuste canônico", () =>
        {
            var profile = CoreLogic.GetOptimizationProfile("custom", new[] { "game_dvr_off", "mouse_no_accel", "power" });
            Assert.True(profile is not null);
            Assert.Equal("gamedvr", profile!.TweakIds[0]);
            Assert.Equal("mouse", profile.TweakIds[1]);
            Assert.Equal("power", profile.TweakIds[2]);
            Assert.Equal("Desativar Game DVR", CoreLogic.GetTweakTitle("game_dvr_off"));
            Assert.Equal("Desligar aceleração do mouse", CoreLogic.GetTweakTitle("mouse_no_accel"));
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
