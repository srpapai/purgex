namespace PurgeX;

/// <summary>
/// Stub mínimo para compilar LicenseService.cs nos testes sem incluir Licensing.cs
/// (que depende de System.Management). Os testes de fluxo usam ValidatorOverride e
/// nunca exercitam LoadTicket/SaveTicket.
/// </summary>
internal static class Licensing
{
    public static string MachineId() => "PX-TESTE";

    public static LicenseTicket? VerifyTicket(string ticket, string machineId) => null;
}
