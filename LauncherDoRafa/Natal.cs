using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace LauncherDoRafa;

/// <summary>As datas do Natal de 2026 no launcher: tudo some sozinho, sem precisar de versão nova.</summary>
public static class Natal
{
    /// <summary>A neve e as luzes: até o Dia de Reis (o dia 6 inteiro).</summary>
    public static bool Season(DateTime now) => now >= new DateTime(2026, 12, 20) && now < new DateTime(2027, 1, 7);
    /// <summary>O aviso BOAS FESTAS EM VICE CITY, uma vez por pessoa: até o dia 1º.</summary>
    public static bool Greeting(DateTime now) => now >= new DateTime(2026, 12, 20) && now < new DateTime(2027, 1, 2);
    /// <summary>As sugestões fecham no fim do dia 27/12 em Brasília (o servidor confere: servidor-online/sugestoes.py).</summary>
    public static readonly DateTimeOffset SuggestionsEnd = new(2026, 12, 28, 0, 0, 0, TimeSpan.FromHours(-3));
    public static bool SuggestionsOpen(DateTimeOffset now) => now < SuggestionsEnd;
}

/// <summary>
/// A virada para 2027, pelo relógio do PC de cada um: no dia 31 a contagem até a meia-noite, e no dia 1º o FELIZ 2027 até as
/// 18h. O aviso abre toda vez que o launcher abre nesse período e some sozinho depois.
/// </summary>
public static class NewYear
{
    public static readonly DateTime Midnight = new(2027, 1, 1);
    public static bool Showing(DateTime now) => now >= new DateTime(2026, 12, 31) && now < new DateTime(2027, 1, 1, 18, 0, 0);
    public static bool Arrived(DateTime now) => now >= Midnight;
    /// <summary>Quanto falta, "05:49:12". Arredonda para cima: o zero só aparece na hora da virada.</summary>
    public static string Left(DateTime now)
    {
        var s = Math.Max(0, (long)Math.Ceiling((Midnight - now).TotalSeconds));
        return $"{s / 3600:00}:{s / 60 % 60:00}:{s % 60:00}";
    }
}

/// <summary>
/// A neve do Natal, bem leve: poucos flocos, devagar, atrás dos botões e dos cartões (e um varal de luzes, se pedido).
/// Desenha 20 vezes por segundo e só com Running ligado (a janela em uso e nenhum jogo aberto): parada, não gasta nada.
/// </summary>
public sealed class SnowLayer : Control
{
    private readonly record struct Flake(double X, double Y, double R, double Speed, double Sway, double Phase, IBrush Brush);
    private static readonly IBrush[] Whites = new[] { 0.3, 0.48, 0.7 }.Select(o => (IBrush)new SolidColorBrush(Colors.White, o).ToImmutable()).ToArray();
    private static readonly Color[] LightColors = [Color.Parse("#FF2A6D"), Color.Parse("#FFD166"), Color.Parse("#2EE6C8")];
    private static readonly IPen Wire = new Pen(new SolidColorBrush(Color.Parse("#59FFFFFF")), 1).ToImmutable();

    private readonly Flake[] _flakes;
    private readonly DispatcherTimer _timer;
    private DateTime _last;
    private double _t = 9; // já com os flocos espalhados

    /// <summary>O varal de luzes na borda de cima.</summary>
    public bool Lights { get; set; }

    public SnowLayer()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        var rnd = new Random(2412); // sempre a mesma neve: as prévias não mudam de uma vez para a outra
        _flakes = Enumerable.Range(0, 46).Select(_ =>
        {
            var depth = rnd.NextDouble(); // os de perto são maiores, mais rápidos e mais claros
            return new Flake(rnd.NextDouble(), rnd.NextDouble(), 1 + 1.9 * depth, 16 + 24 * depth, 6 + 12 * rnd.NextDouble(), rnd.NextDouble() * Math.Tau, Whites[(int)(depth * 2.99)]);
        }).ToArray();
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Background, (_, _) => Tick());
        _timer.Stop();
    }

    public bool Running
    {
        get => _timer.IsEnabled;
        set
        {
            if (value == _timer.IsEnabled) return;
            _last = DateTime.UtcNow;
            if (value) _timer.Start(); else _timer.Stop();
        }
    }

    private void Tick()
    {
        var now = DateTime.UtcNow;
        _t += Math.Min(0.2, (now - _last).TotalSeconds); // voltou de uma pausa: continua de onde estava
        _last = now;
        if (IsEffectivelyVisible) InvalidateVisual();
    }

    public override void Render(DrawingContext g)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 1 || h < 1) return;
        foreach (var f in _flakes)
        {
            var y = (f.Y * (h + 12) + f.Speed * _t) % (h + 12) - 6;
            var x = f.X * w + Math.Sin(_t * 0.6 + f.Phase) * f.Sway;
            g.DrawEllipse(f.Brush, null, new Point(x, y), f.R, f.R);
        }
        if (Lights) DrawLights(g, w);
    }

    private void DrawLights(DrawingContext g, double w)
    {
        const int PerSpan = 6;
        var spans = Math.Max(2, (int)Math.Round(w / 190));
        var step = w / spans;
        Point At(double k) // k em vãos: 0 no canto esquerdo, 1 no primeiro gancho...
        {
            var u = k - Math.Floor(k);
            return new Point(k * step, 1 + 4 * 11 * u * (1 - u));
        }
        var bulb = 0;
        for (var s = 0; s < spans; s++)
            for (var i = 0; i < PerSpan; i++, bulb++)
            {
                g.DrawLine(Wire, At(s + i / (double)PerSpan), At(Math.Min(spans - 1e-9, s + (i + 1) / (double)PerSpan)));
                var p = At(s + (i + 0.5) / PerSpan) + new Point(0, 3);
                var on = 0.65 + 0.35 * Math.Sin(_t * 1.6 + bulb * 2.1); // acendem e apagam devagar, cada uma na sua vez
                var c = LightColors[bulb % LightColors.Length];
                g.DrawEllipse(new SolidColorBrush(c, 0.22 * on).ToImmutable(), null, p, 6, 6);
                g.DrawEllipse(new SolidColorBrush(c, on).ToImmutable(), null, p, 2.2, 2.6);
            }
    }
}
