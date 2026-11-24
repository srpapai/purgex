namespace PurgeX;

/// <summary>
/// Histórico local de mudanças. É só persistência + formatação: quem sabe desfazer cada tipo é a MainWindow
/// (ela já tem os mecanismos de restauração), então não criamos aqui um segundo sistema de undo.
/// </summary>
internal static class ChangeJournal
{
    private const int MaxRecords = 100;

    public static void Record(
        AppSettings settings,
        string kind,
        string name,
        string detail,
        string undoKind = "",
        Dictionary<string, string?>? backup = null,
        byte[]? binaryBackup = null)
    {
        try
        {
            settings.Changes.Add(new ChangeRecord
            {
                When = DateTime.Now,
                Kind = kind,
                Name = name,
                Detail = detail,
                UndoKind = undoKind,
                Backup = backup is null ? new() : new Dictionary<string, string?>(backup),
                BinaryBackup = binaryBackup,
            });
            while (settings.Changes.Count > MaxRecords) settings.Changes.RemoveAt(0);
            settings.Save();
        }
        catch (Exception ex) { ErrorLog.Append("historico", ex); }
    }

    public static string Line(ChangeRecord c) => CoreLogic.ChangeLine(c.When,
        string.IsNullOrWhiteSpace(c.Name) ? c.Kind : c.Name, c.Detail, !string.IsNullOrWhiteSpace(c.UndoKind));

    public static string UndoLabel(string undoKind) => undoKind switch
    {
        "TweakBackup" => "Restaurar originais",
        "StartupRemoved" => "Restaurar removidos",
        "ComDbBackup" => "Restaurar ComDB",
        "MakerDrivers" => "Restaurar drivers seriais",
        "RebootOrOcReset" => "Reiniciar o PC ou usar a aba OC",
        _ => "Somente informação"
    };
}
