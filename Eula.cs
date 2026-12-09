using System.IO;

namespace PurgeX;

/// <summary>Termos de uso e registro local da aceitação (minuta para revisão do titular).</summary>
internal static class Eula
{
    private const string Version = "1.0";

    private static string FilePath => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PurgeX", "eula.json");

    public static bool Accepted
    {
        get
        {
            try
            {
                if (!File.Exists(FilePath)) return false;
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(FilePath));
                return doc.RootElement.TryGetProperty("version", out var v) && v.GetString() == Version
                       && doc.RootElement.TryGetProperty("accepted", out var a) && a.GetBoolean();
            }
            catch { return false; }
        }
    }

    public static void Accept()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath) ?? "");
            CoreLogic.AtomicWriteAllText(FilePath,
                $"{{\"version\":\"{Version}\",\"accepted\":true,\"at\":\"{DateTime.Now:o}\"}}");
        }
        catch { }
    }

    public const string Text = @"
PURGEX — TERMOS DE USO (minuta v1.0)
Titular: Srpapai

1. ACEITAÇÃO. Ao usar este programa você concorda com estes termos. Se não concordar, não use o PURGEX.

2. LICENÇA. O uso é pessoal, intransferível e limitado aos computadores de sua propriedade ou sob sua
   responsabilidade. A chave de ativação é vinculada ao hardware e não pode ser compartilhada.

3. PERMISSÕES. Você pode usar o app para inspecionar hardware, limpar arquivos temporários, ajustar configurações
   do Windows e receber recomendações de overclock. Toda alteração é precedida de confirmação.

4. RESTRIÇÕES. É proibida a engenharia reversa, redistribuir o executável, remover a tranca de licença, ou usar o
   programa para danificar sistemas de terceiros. O código-fonte é disponibilizado sob licença MIT separada;
   os termos desta seção valem para o executável distribuído.

5. SEU É O CONTROLE. O analisador de overclock apenas lê dados e sugere valores: ele não escreve na BIOS, não
   altera a memória e não aplica PBO/Curve Optimizer. Aplicar qualquer sugestão é decisão sua e de sua
   responsabilidade. Overclock pode anular garantia, causar instabilidade ou perda de dados.

6. BACKUP. Antes de usar funções que mexem em registro, serviços, drivers, inicialização ou arquivos, faça backup
   e crie um ponto de restauração. Revise sempre o resumo mostrado antes de confirmar.

7. PRIVACIDADE. O PURGEX funciona offline. Não há telemetria, coleta de dados ou envio automático à internet.
   Configurações, chave, histórico e registros de erro ficam apenas em %AppData%\PurgeX neste computador.
   A verificação de atualizações é opcional e pode ser desativada no build local.

8. TERCEIROS. Componentes de terceiros (LibreHardwareMonitor, NVML, PawnIO, winget e utilitários do Windows)
   têm licenças próprias. O PURGEX não é afiliado à AMD, NVIDIA, Microsoft ou fabricantes de placas-mãe.

9. SEM GARANTIA. O programa é fornecido ""como está"", sem garantias de qualquer natureza, dentro do permitido
   pela lei. O titular não se responsabiliza por perdas decorrentes do uso, incluindo perda de dados ou
   instabilidade de hardware.

10. ALTERAÇÕES. Estes termos podem mudar em versões futuras; a aceitação registrada vale para a versão exibida
    no momento do aceite e será solicitada novamente se o texto mudar.

11. LEI. Este contrato é regido pela legislação brasileira.
";
}
