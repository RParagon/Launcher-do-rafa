using LauncherDoRafa;

/// <summary>As datas do Natal: a neve até 6/1, o aviso até 1/1 e as sugestões até o fim do dia 27/12 em Brasília.</summary>
static class NatalTests
{
    public static void Run(Action<bool, string> check)
    {
        check(Natal.Season(new DateTime(2026, 12, 24)) && Natal.Season(new DateTime(2027, 1, 6, 23, 59, 0)) && !Natal.Season(new DateTime(2027, 1, 7))
              && !Natal.Season(new DateTime(2026, 11, 1)), "Christmas: the snow ends by itself");
        check(Natal.Greeting(new DateTime(2027, 1, 1, 20, 0, 0)) && !Natal.Greeting(new DateTime(2027, 1, 2)), "Christmas: the greeting ends by itself");
        check(Natal.SuggestionsOpen(new DateTimeOffset(2026, 12, 28, 2, 59, 0, TimeSpan.Zero)) && !Natal.SuggestionsOpen(new DateTimeOffset(2026, 12, 28, 3, 0, 0, TimeSpan.Zero)),
            "Christmas: suggestions close at the end of 27/12 in Brasília, like the server");
    }
}
