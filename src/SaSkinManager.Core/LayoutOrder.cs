namespace SaSkinManager.Core;

/// <summary>Ordem dos painéis escolhida pelo usuário.</summary>
public static class LayoutOrder
{
    public static readonly string[] Panels = { "chars", "preview", "skins" };

    /// <summary>
    /// Ordem salva, ignorando nomes desconhecidos ou repetidos; o que faltar (ex.: painel novo numa
    /// atualização) vai para o fim.
    /// </summary>
    public static List<string> Normalize(IEnumerable<string>? saved, IReadOnlyList<string> defaults)
    {
        var result = (saved ?? Array.Empty<string>()).Where(defaults.Contains).Distinct().ToList();
        result.AddRange(defaults.Where(d => !result.Contains(d)));
        return result;
    }

    /// <summary>Move o item para a posição pedida (limitada às bordas).</summary>
    public static List<string> MoveTo(IReadOnlyList<string> order, string key, int index)
    {
        var result = order.ToList();
        if (!result.Remove(key)) return result;
        result.Insert(Math.Clamp(index, 0, result.Count), key);
        return result;
    }

    /// <summary>Em qual coluna cai a posição x, dadas as larguras e o espaço entre elas.</summary>
    public static int IndexAt(double x, IReadOnlyList<double> widths, double gap)
    {
        double right = 0;
        for (int i = 0; i < widths.Count - 1; i++)
        {
            right += widths[i];
            if (x < right + gap / 2) return i;
            right += gap;
        }
        return Math.Max(0, widths.Count - 1);
    }
}
