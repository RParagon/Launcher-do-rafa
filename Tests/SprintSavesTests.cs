using System.IO.Compression;
using System.Text.Json;
using LauncherDoRafa;

/// <summary>A faixa da meta (o "sprint" do /doar/meta e o O QUE VEM do NOVIDADES.md) e os saves prontos / apagar um espaço.</summary>
static class SprintSavesTests
{
    public static void Run(Action<bool, string> check)
    {
        DonationSprint? P(string json) { using var d = JsonDocument.Parse(json); return DonationSprint.Parse(d.RootElement); }
        var until = new DateTimeOffset(2026, 12, 15, 2, 59, 59, TimeSpan.Zero); // segunda 23:59:59 em Brasília
        var s = P("""{"meta":5000,"arrecadado":3000,"sprint":{"meta":1500,"arrecadado":620.5,"doacoes":23,"desde":1765508400,"ate":""" + until.ToUnixTimeSeconds() + ""","batida":false,"encerrada":false}}""");
        check(s is { Goal: 1500, Raised: 620.5, Donations: 23, Reached: false } && s.Until == until && Math.Abs(s.Percent - 41.37) < 0.01, "o sprint do /doar/meta");
        check(P("""{"meta":5000,"arrecadado":3000}""") is null && P("""{"sprint":null}""") is null && P("""{"sprint":{"meta":0,"ate":1}}""") is null,
            "servidor antigo, sem meta curta ou meta zerada: sem faixa");
        check(s!.Visible(until.AddHours(-1)) && !s.Visible(until.AddMinutes(1)), "acabou sem bater: a faixa some");
        var hit = s with { Raised = 1600, Reached = true };
        check(hit.Visible(until.AddDays(1)) && !hit.Visible(until.AddDays(3)) && hit.Percent == 100, "bateu: mostra por 2 dias depois do fim");
        check(DonationSprint.Left(TimeSpan.FromHours(38.2)) == Tr.F("faltam {0}d {1}h", 1, 14) && DonationSprint.Left(TimeSpan.FromMinutes(95)) == Tr.F("faltam {0}h {1}min", 1, 35)
            && DonationSprint.Left(TimeSpan.FromSeconds(20)) == Tr.F("faltam {0}min", 1) && DonationSprint.Left(TimeSpan.FromSeconds(-5)) == "", "o tempo que falta");

        var md = "# Novidades\n<!--\n## Próxima versão\n- comentário não conta\n-->\n\n## Próxima versão\n\n- **Um**: primeiro\n- Dois\n\n## v4.0.7 · 13/12/2026\n\n- já saiu\n";
        check(Changelog.Upcoming(md) is ["**Um**: primeiro", "Dois"], "O QUE VEM: só a Próxima versão (sem o comentário nem a versão publicada)");
        check(Changelog.Upcoming("## Próxima versão\n\n## v4.0.7\n- x\n").Count == 0, "Próxima versão vazia (logo depois de publicar): botão escondido");

        // as novidades no idioma do launcher (report #221): toda linha da Próxima versão tem as 4 traduções, e nenhuma
        // tradução sobra de uma linha que mudou no NOVIDADES.md
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "NOVIDADES.md"))) dir = dir.Parent;
        var news = dir is null ? "" : File.ReadAllText(Path.Combine(dir.FullName, "NOVIDADES.md"));
        var lines = news.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("- ")).Select(l => l[2..].Trim()).ToHashSet();
        var missing = Changelog.Upcoming(news).Where(l => !Tr.NewsTranslated(l)).ToList();
        check(news.Length > 0 && missing.Count == 0, "NOVIDADES: toda linha da Próxima versão traduzida no TrNews.cs" + string.Concat(missing.Select(m => "\n  sem tradução: " + m)));
        var stale = Tr.NewsKeys.Where(k => !lines.Contains(k)).ToList();
        check(stale.Count == 0, "TrNews.cs: só linhas que estão no NOVIDADES.md" + string.Concat(stale.Select(m => "\n  não está no NOVIDADES: " + m)));
        var first = Tr.NewsKeys.First();
        Tr.Init("en"); var en = Tr.News(first); var other = Tr.News("linha sem tradução");
        Tr.Init("fa"); var fa = Tr.News(first);
        Tr.Init("pt");
        check(en != first && other == "linha sem tradução" && fa != first && fa != en && Tr.News(first) == first, "NOVIDADES no idioma do launcher; sem tradução, em português");

        // a ordem arrastada da barra lateral: a da pessoa primeiro; instalado depois entra no fim, na ordem do ranking
        check(SidebarDrag.Apply(["a", "b", "c", "d"], []) is ["a", "b", "c", "d"], "sem arrastar: a ordem do ranking");
        check(SidebarDrag.Apply(["a", "b", "c", "d"], ["c", "a"]) is ["c", "a", "b", "d"], "arrastados primeiro, os outros na ordem do ranking");
        check(SidebarDrag.Apply(["a", "b"], ["x", "b", "b", "a"]) is ["b", "a"], "port que saiu ou repetido não atrapalha");
        check(SidebarDrag.Target([10, 30, 50], 5) == 0 && SidebarDrag.Target([10, 30, 50], 31) == 2 && SidebarDrag.Target([10, 30, 50], 99) == 3,
            "onde o port arrastado cai, pelo meio de cada um");

        // os saves prontos estão no .exe e têm o que dizem
        foreach (var r in ReadySave.All)
        {
            check(r.Available, $"o save pronto {r.Resource} vai dentro do launcher");
            var tmp = r.ExtractToTemp();
            try
            {
                using var z = ZipFile.OpenRead(tmp);
                check(z.Entries.All(e => e.FullName.StartsWith("saves/", StringComparison.Ordinal)), $"{r.Resource}: só saves/ (sem as configurações de quem gravou)");
                var list = SaveProgress.InArchive(z);
                var missions = list.Select(x => x.Mission).ToList();
                var manual = list.Where(x => x.Slot != "SARC0015").Select(x => x.Mission).ToList();
                check(manual.Count == manual.Distinct().Count(), $"{r.Resource}: um save por missão (mais o automático)");
                if (r.Resource.EndsWith("capitulo-1.zip")) check(list.Count == 12 && missions.Contains("Gone Fishing") && missions.Contains("Recalibration"), "capítulo 1: 12 missões");
                if (r.Resource.EndsWith("capitulo-2.zip")) check(list.Count == 13 && missions.Contains("Down to Earth") && missions.Contains("Afternoon Delight"), "capítulo 2: 13 saves (12 missões e o automático)");
                if (r.Resource.EndsWith("capitulo-3.zip")) check(list.Count == 11 && missions.Contains("Moses") && missions.Contains("Mami Knows Best"), "capítulo 3: 11 missões");
            }
            finally { File.Delete(tmp); }
        }

        // apagar um espaço: backup de tudo antes, só aquela pasta sai
        var root = Path.Combine(Path.GetTempPath(), $"ldr_slot_{Guid.NewGuid():N}");
        try
        {
            var user = Path.Combine(root, "data", "saves", "0009000000000001", "00000000-0000-0000-0000-00007952987a");
            foreach (var slot in new[] { "SARC0000~aa", "SARC0001~bb", "Player~cc" })
            {
                Directory.CreateDirectory(Path.Combine(user, slot, "v1"));
                File.WriteAllText(Path.Combine(user, slot, "v1", "0"), slot);
            }
            var data = Path.Combine(root, "data");
            var backups = Path.Combine(root, "backups");
            check(SaveBackups.SlotDir(data, "SARC0001") == Path.Combine(user, "SARC0001~bb") && SaveBackups.SlotDir(data, "SARC0009") is null
                && SaveBackups.SlotDir(data, "../x") is null, "acha a pasta do espaço (e recusa nome que não é de espaço)");
            var zip = SaveBackups.DeleteSlot(data, backups, "SARC0001");
            check(!Directory.Exists(Path.Combine(user, "SARC0001~bb")) && Directory.Exists(Path.Combine(user, "SARC0000~aa")) && Directory.Exists(Path.Combine(user, "Player~cc")),
                "apagou só aquele espaço");
            using (var z = ZipFile.OpenRead(zip))
                check(z.Entries.Any(e => e.FullName.Replace('\\', '/').EndsWith("SARC0001~bb/v1/0")) && Path.GetFileName(zip).StartsWith("antes de apagar SARC0001"),
                    "o backup de antes tem o espaço apagado");
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }
}
