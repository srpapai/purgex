using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace PurgeX;

/// <summary>
/// Regras puras de retenção usadas por sessões longas. Nenhuma função toca arquivo, WPF ou hardware;
/// os chamadores aplicam o resultado. Assim os limites podem ser testados sem efeito colateral.
/// </summary>
public static class Retention
{
    public const int BenchPerTest = 10;
    public const int StressLogLines = 200;
    public const int FpsCacheMaxEntries = 2000;
    public const int ErrorLogMaxBytes = 1_048_576;
    public const int ErrorLogBackups = 3;
    public const int QuarantineKeep = 3;
    public const int DriverPerVendor = 1;
    public static readonly TimeSpan DriverMaxAge = TimeSpan.FromDays(30);

    /// <summary>Mantém os N mais recentes de cada teste e devolve em ordem cronológica decrescente.</summary>
    public static List<T> CapBenchRecords<T>(IEnumerable<T> items, Func<T, string> test, Func<T, DateTime> date,
        int perTest = BenchPerTest)
        => items.GroupBy(test)
                .SelectMany(g => g.OrderByDescending(date).Take(perTest))
                .OrderByDescending(date)
                .ToList();

    /// <summary>Remove do cache entradas vencidas e, se ainda passar do teto, as mais antigas.</summary>
    public static int PruneExpired<T>(IDictionary<string, T> cache, Func<T, DateTime> fetched, DateTime now,
        TimeSpan ttl, int maxEntries)
    {
        if (cache.Count == 0) return 0;
        int before = cache.Count;

        foreach (string key in cache.Where(kv => now - fetched(kv.Value) >= ttl)
                                    .Select(kv => kv.Key).ToList())
            cache.Remove(key);

        if (maxEntries > 0 && cache.Count > maxEntries)
        {
            foreach (string key in cache.OrderBy(kv => fetched(kv.Value))
                                        .Select(kv => kv.Key)
                                        .Take(cache.Count - maxEntries)
                                        .ToList())
                cache.Remove(key);
        }
        return before - cache.Count;
    }

    /// <summary>Poda PIDs que pararam de apresentar frames há muito tempo. Nunca toca em PID ativo.</summary>
    public static int PruneStalePids(IDictionary<int, long> lastSeen, IDictionary<int, Queue<double>> presents,
        long now, long staleTicks)
    {
        if (staleTicks <= 0) return 0;
        var stale = lastSeen.Where(kv => now - kv.Value >= staleTicks).Select(kv => kv.Key).ToList();
        foreach (int pid in stale)
        {
            lastSeen.Remove(pid);
            presents.Remove(pid);
        }
        return stale.Count;
    }

    /// <summary>Corta uma lista visual pelo início, preservando as linhas mais recentes.</summary>
    /// <remarks>Não-genérico para aceitar diretamente o ItemCollection do WPF.</remarks>
    public static void Trim(IList items, int max)
    {
        while (items.Count > max) items.RemoveAt(0);
    }

    /// <summary>Mantém apenas as quarentenas mais recentes de um arquivo corrompido.</summary>
    public static IReadOnlyList<string> SelectQuarantinesToDelete(IEnumerable<string> files, int keep)
        => files.OrderByDescending(f => f, StringComparer.Ordinal).Skip(Math.Max(0, keep)).ToList();

    /// <summary>
    /// Instaladores em %TEMP%: mantém o mais recente de cada fabricante e descarta os com mais de
    /// <paramref name="maxAge"/>. Caminhos em uso são preservados mesmo se sejam antigos.
    /// </summary>
    public static IReadOnlyList<string> SelectDriverInstallersToDelete(
        IEnumerable<(string Path, string Vendor, DateTime LastWriteUtc, long Length)> files,
        DateTime nowUtc, TimeSpan maxAge, int keepPerVendor, ISet<string>? activePaths = null)
    {
        var active = activePaths ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var group in files.GroupBy(f => f.Vendor, StringComparer.OrdinalIgnoreCase))
        {
            var ordered = group.Where(f => !active.Contains(f.Path))
                               .OrderByDescending(f => f.LastWriteUtc)
                               .ThenByDescending(f => f.Path, StringComparer.Ordinal)
                               .ToList();
            for (int i = 0; i < ordered.Count; i++)
            {
                if (i >= keepPerVendor || nowUtc - ordered[i].LastWriteUtc >= maxAge)
                    result.Add(ordered[i].Path);
            }
        }
        return result;
    }

    /// <summary>
    /// Ordem em que o log é rotacionado: do backup mais antigo para o mais novo, terminando no ativo.
    /// </summary>
    public static IReadOnlyList<(string From, string To)> RotationSteps(string active, int backups)
    {
        var steps = new List<(string, string)>();
        for (int i = backups; i >= 2; i--) steps.Add((active + "." + (i - 1), active + "." + i));
        steps.Add((active, active + ".1"));
        return steps;
    }
}
