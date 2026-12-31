using LauncherDoRafa;

/// <summary>As datas do Natal: a neve até 6/1, o aviso até 30/12 (no 31 entram os enfeites de Ano Novo) e as sugestões até o fim do dia 27/12 em Brasília.</summary>
static class NatalTests
{
    public static void Run(Action<bool, string> check)
    {
        check(Natal.Season(new DateTime(2026, 12, 24)) && Natal.Season(new DateTime(2027, 1, 6, 23, 59, 0)) && !Natal.Season(new DateTime(2027, 1, 7))
              && !Natal.Season(new DateTime(2026, 11, 1)), "Christmas: the snow ends by itself");
        check(Natal.Greeting(new DateTime(2026, 12, 30, 23, 0, 0)) && !Natal.Greeting(new DateTime(2026, 12, 31)) && !NewYear.Look(new DateTime(2026, 12, 30, 23, 0, 0)) && NewYear.Look(new DateTime(2026, 12, 31)), "Christmas: the greeting ends by itself");
        check(Natal.SuggestionsOpen(new DateTimeOffset(2026, 12, 28, 2, 59, 0, TimeSpan.Zero)) && !Natal.SuggestionsOpen(new DateTimeOffset(2026, 12, 28, 3, 0, 0, TimeSpan.Zero)),
            "Christmas: suggestions close at the end of 27/12 in Brasília, like the server");
        check(!NewYear.Showing(new DateTime(2026, 12, 30, 23, 59, 59)) && NewYear.Showing(new DateTime(2026, 12, 31)) && NewYear.Showing(new DateTime(2027, 1, 1, 17, 59, 59))
              && !NewYear.Showing(new DateTime(2027, 1, 1, 18, 0, 0)), "New Year: from the start of 31/12 to 18:00 on 1/1");
        check(!NewYear.Arrived(NewYear.Midnight.AddMilliseconds(-1)) && NewYear.Arrived(NewYear.Midnight), "New Year: turns at midnight");
        check(NewYear.Left(new DateTime(2026, 12, 31)) == "24:00:00" && NewYear.Left(new DateTime(2026, 12, 31, 18, 10, 48)) == "05:49:12"
              && NewYear.Left(NewYear.Midnight.AddMilliseconds(-300)) == "00:00:01" && NewYear.Left(NewYear.Midnight) == "00:00:00", "New Year: the countdown");
    }
}
