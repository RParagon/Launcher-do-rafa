using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace LauncherDoRafa;

/// <summary>As datas do Natal de 2026 no launcher: tudo some sozinho, sem precisar de versão nova.</summary>
public static class Natal
{
    /// <summary>Os enfeites no fundo (a neve no Natal; de 31/12 em diante, os fogos: NewYear.Look): até o Dia de Reis (o dia 6 inteiro).</summary>
    public static bool Season(DateTime now) => now >= new DateTime(2026, 12, 20) && now < new DateTime(2027, 1, 7);
    /// <summary>O aviso BOAS FESTAS EM VICE CITY, uma vez por pessoa: até o dia 30 (no 31 entra a virada).</summary>
    public static bool Greeting(DateTime now) => now >= new DateTime(2026, 12, 20) && now < new DateTime(2026, 12, 31);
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
    /// <summary>Os enfeites do fundo são os de Ano Novo (fogos e confete dourado), não a neve.</summary>
    public static bool Look(DateTime now) => now >= new DateTime(2026, 12, 31);
    /// <summary>Quanto falta, "05:49:12". Arredonda para cima: o zero só aparece na hora da virada.</summary>
    public static string Left(DateTime now)
    {
        var s = Math.Max(0, (long)Math.Ceiling((Midnight - now).TotalSeconds));
        return $"{s / 3600:00}:{s / 60 % 60:00}:{s % 60:00}";
    }
}

/// <summary>
/// A neve do Natal, bem leve: poucos flocos, devagar, atrás dos botões e dos cartões (e um varal de luzes, se pedido).
/// Com Party, os enfeites de Ano Novo: confete dourado no lugar dos flocos e fogos de vez em quando na parte de cima.
/// Desenha 20 vezes por segundo e só com Running ligado (a janela em uso e nenhum jogo aberto): parada, não gasta nada.
/// </summary>
public sealed class SnowLayer : Control
{
    private readonly record struct Flake(double X, double Y, double R, double Speed, double Sway, double Phase, IBrush Brush);
    private static readonly IBrush[] Whites = new[] { 0.3, 0.48, 0.7 }.Select(o => (IBrush)new SolidColorBrush(Colors.White, o).ToImmutable()).ToArray();
    private static readonly Color[] LightColors = [Color.Parse("#FF2A6D"), Color.Parse("#FFD166"), Color.Parse("#2EE6C8")];
    private static readonly IPen Wire = new Pen(new SolidColorBrush(Color.Parse("#59FFFFFF")), 1).ToImmutable();

    private static readonly IBrush[] Golds = new[] { ("#FFD166", 0.75), ("#FFF1C9", 0.6), ("#FF6A95", 0.65), ("#F0A93B", 0.7) }
        .Select(c => (IBrush)new SolidColorBrush(Color.Parse(c.Item1), c.Item2).ToImmutable()).ToArray();
    private static readonly Color[] PartyLights = [Color.Parse("#FFD166"), Color.Parse("#FFF1C9")];
    // os traços dos fogos prontos por cor e por brilho: nada é criado a cada quadro
    private const int Fades = 8;
    private static readonly IPen[][] Sparks = new[] { "#FFD166", "#FF6A95", "#FFF1C9", "#2EE6C8" }
        .Select(c => Enumerable.Range(1, Fades).Select(i => (IPen)new Pen(new SolidColorBrush(Color.Parse(c), 0.85 * i / Fades), 1.7, lineCap: PenLineCap.Round).ToImmutable()).ToArray()).ToArray();

    private readonly Flake[] _flakes;
    private readonly DispatcherTimer _timer;
    private DateTime _last;
    private double _t = 9.8; // já com os flocos espalhados (e um dos fogos aberto)

    /// <summary>O varal de luzes na borda de cima.</summary>
    public bool Lights { get; set; }

    /// <summary>Ano Novo: confete dourado e fogos no lugar da neve.</summary>
    public bool Party { get; set; }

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
        if (Party) { DrawFireworks(g, w, h); DrawConfetti(g, w, h); }
        else foreach (var f in _flakes)
        {
            var y = (f.Y * (h + 12) + f.Speed * _t) % (h + 12) - 6;
            var x = f.X * w + Math.Sin(_t * 0.6 + f.Phase) * f.Sway;
            g.DrawEllipse(f.Brush, null, new Point(x, y), f.R, f.R);
        }
        if (Lights) DrawLights(g, w);
    }

    /// <summary>O confete: papeizinhos que caem girando (a largura muda com o giro).</summary>
    private void DrawConfetti(DrawingContext g, double w, double h)
    {
        for (var i = 0; i < _flakes.Length; i++)
        {
            var f = _flakes[i];
            var y = (f.Y * (h + 12) + f.Speed * _t) % (h + 12) - 6;
            var x = f.X * w + Math.Sin(_t * 0.8 + f.Phase) * f.Sway;
            var half = Math.Max(0.5, f.R * 1.2 * Math.Abs(Math.Cos(_t * 1.7 + f.Phase)));
            g.FillRectangle(Golds[i % Golds.Length], new Rect(x - half, y - f.R, half * 2, f.R * 2));
        }
    }

    /// <summary>Os fogos: três lugares que se revezam, cada um estoura uma vez a cada 6,6 s, na parte de cima da janela.</summary>
    private void DrawFireworks(DrawingContext g, double w, double h)
    {
        const double Every = 6.6, Life = 2.4;
        const int Rays = 22;
        for (var slot = 0; slot < 3; slot++)
        {
            var t = _t + slot * Every / 3;
            var turn = (int)(t / Every);
            var p = (t - turn * Every) / Life;
            if (p >= 1) continue;
            double Rnd(int k) { var v = Math.Sin(turn * 127.1 + slot * 311.7 + k * 74.7) * 43758.5453; return v - Math.Floor(v); }
            var c = new Point((0.12 + 0.76 * Rnd(1)) * w, (0.12 + 0.26 * Rnd(2)) * h);
            var size = (0.13 + 0.07 * Rnd(3)) * h;
            var pen = Sparks[(turn + slot) % Sparks.Length][Math.Clamp((int)((1 - p * p) * Fades), 0, Fades - 1)];
            var outer = 1 - Math.Pow(1 - p, 3); // abre rápido e vai parando
            var inner = 1 - Math.Pow(1 - Math.Max(0, p - 0.09), 3);
            for (var r = 0; r < Rays; r++)
            {
                var a = Math.Tau * r / Rays;
                var len = size * (r % 2 == 0 ? 1 : 0.66);
                Point At(double k, double fall) => c + new Point(Math.Cos(a) * len * k, Math.Sin(a) * len * k + 0.35 * size * fall * fall); // e cai um pouco
                g.DrawLine(pen, At(inner, Math.Max(0, p - 0.09)), At(outer, p));
            }
        }
    }

    private void DrawLights(DrawingContext g, double w)
    {
        var colors = Party ? PartyLights : LightColors;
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
                var c = colors[bulb % colors.Length];
                g.DrawEllipse(new SolidColorBrush(c, 0.22 * on).ToImmutable(), null, p, 6, 6);
                g.DrawEllipse(new SolidColorBrush(c, on).ToImmutable(), null, p, 2.2, 2.6);
            }
    }
}
