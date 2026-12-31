using System.Reflection;
using LauncherDoRafa;

/// <summary>
/// A arte de cada port não muda quando entra um port novo: a PortArtOrder só cresce no fim (na 4.5.1 o ReVIve, entrando
/// no meio da DefaultPortOrder, empurrou a arte de todos os de depois: o VODKA ficou com a do larp DILIH).
/// </summary>
static class ArtOrderTests
{
    public static void Run(Action<bool, string> check)
    {
        // as capas da 4.5.0, as de sempre
        check(MainWindow.PortArtFileFor("nvidia") == "art/p01.jpg", "Arte: Victory NVIDIA com a p01");
        check(MainWindow.PortArtFileFor(Darner.Key) == "art/p02.jpg", "Arte: Darner com a p02");
        check(MainWindow.PortArtFileFor(Larp.DilihKey) == "art/p17.jpg", "Arte: larp DILIH com a p17");
        check(MainWindow.PortArtFileFor(Larp.VodkaKey) == "art/p18.jpg", "Arte: VODKA com a p18 (a de antes do ReVIve)");
        check(MainWindow.PortArtFileFor(LarpXmem.Key) == "art/p32.jpg", "Arte: larp-xmem com a p32");
        check(MainWindow.PortArtFileFor(Revive.Key) == "art/p33.jpg", "Arte: ReVIve com a primeira livre (p33)");

        // todo port da lista do launcher tem lugar fixo, e nenhum repete a arte de outro
        var order = (string[])typeof(MainWindow).GetField("DefaultPortOrder", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var missing = order.Where(k => MainWindow.StableArtIndex(k) < 0).ToList();
        check(missing.Count == 0, "Arte: todo port tem lugar na PortArtOrder (port novo entra no FIM dela)" + (missing.Count > 0 ? ": falta " + string.Join(", ", missing) : ""));
        var arts = order.Where(k => !k.StartsWith("donnie") && k is not (Larp.AlphaKey or Larp.AlphaAmdKey)).Select(MainWindow.PortArtFileFor).ToList();
        check(arts.Distinct().Count() == arts.Count, "Arte: nenhum port repete a arte de outro");
        check(MainWindow.PortArtOrder.Distinct().Count() == MainWindow.PortArtOrder.Length, "Arte: a PortArtOrder sem chave repetida");

        // a ordem "mais recentes / mais antigos" da biblioteca: todo port tem a data de entrada no launcher, sem repetir
        var added = (string[])typeof(MainWindow).GetField("PortAddedOrder", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var noDate = order.Where(k => !added.Contains(k)).ToList();
        check(noDate.Count == 0, "Biblioteca: todo port na PortAddedOrder (port novo entra no FIM dela)" + (noDate.Count > 0 ? ": falta " + string.Join(", ", noDate) : ""));
        check(added.Distinct().Count() == added.Length, "Biblioteca: a PortAddedOrder sem chave repetida");
        check(added[^1] == Larp.VodkaContKey && Array.IndexOf(added, "nvidia") == 0, "Biblioteca: o Victory NVIDIA é o mais antigo e o Vodka Continued o mais novo");
    }
}

/// <summary>O aviso do Ultrawide (report #205): só quando nenhum monitor é mais largo que 2:1.</summary>
static class UltrawideWarnTests
{
    public static void Run(Action<bool, string> check)
    {
        check(MainWindow.NoWideScreen([(3840, 2160)]), "Ultrawide: um 4K 16:9 não é ultrawide (avisa)");
        check(MainWindow.NoWideScreen([(1920, 1200), (1920, 1080)]), "Ultrawide: 16:10 e 16:9 não são ultrawide (avisa)");
        check(!MainWindow.NoWideScreen([(1920, 1080), (3440, 1440)]), "Ultrawide: com um 21:9 ligado, nada de aviso");
        check(!MainWindow.NoWideScreen([(5120, 1440)]), "Ultrawide: 32:9 é ultrawide");
        check(!MainWindow.NoWideScreen([]), "Ultrawide: sem saber os monitores, nada de aviso");
    }
}
