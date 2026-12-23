using LauncherDoRafa;

/// <summary>O passo a passo do volante (WheelSetup) com marcas diferentes, e o que vai para a rafa_volante.dll.</summary>
static class WheelTests
{
    private static Wheel.State S(int x = 32768, int y = 65535, int z = 32768, int r = 65535, uint buttons = 0) => new([x, y, z, r, 0, 0], buttons);

    public static void Run(Action<bool, string> check)
    {
        // Logitech: tudo num aparelho só, com os pedais ao contrário (solto = 65535)
        const string G29 = "046D:C24F";
        var w = new WheelSetup();
        void Feed(params Wheel.State[] states) { foreach (var s in states) w.Feed(new Dictionary<string, Wheel.State> { [G29] = s }); }
        check(!w.Next(), "wheel: nothing connected, stays on the first step");
        Feed(S(z: 100), S());
        check(w.Next() && w.Current == WheelSetup.Step.Left, "wheel: rest read");
        check(!w.Next(), "wheel: no movement = same step");
        Feed(S(x: 30000), S(x: 0), S(x: 5000));
        check(w.Next() && w.Current == WheelSetup.Step.Right, "wheel: left");
        Feed(S(x: 0));
        check(!w.Next(), "wheel: right must be the other side");
        Feed(S(x: 65535));
        check(w.Next() && w.Current == WheelSetup.Step.Gas, "wheel: right");
        Feed(S(x: 20000, y: 0), S());
        check(w.Next() && w.Current == WheelSetup.Step.Brake, "wheel: gas, even with the wheel moving");
        Feed(S(r: 0, buttons: 4), S(buttons: 4)); // um botão segurado desde antes não conta
        check(w.Next() && w.Current == WheelSetup.Step.Buttons, "wheel: brake");
        Feed(S(buttons: 4), S(), S(buttons: 1), S(buttons: 1), S());
        check(w.ButtonIndex == 1, "wheel: one press = one button");
        Feed(S(buttons: 1), S());
        check(w.ButtonIndex == 1, "wheel: a used button is ignored");
        while (w.ButtonIndex < WheelSetup.ButtonList.Length - 1) w.Next();
        Feed(S(buttons: 1u << 8));
        check(w.Current == WheelSetup.Step.Done && w.Result() == "dev=046D:C24F;s=0,0,32768,65535;g=0.1,65535,0;b=0.3,65535,0;btn=1000:0.0;tg=0.8", "wheel: Logitech result: " + w.Result());

        // pedais em outro aparelho, e os dois no mesmo eixo (um para cada lado)
        w = new WheelSetup();
        void Two(Wheel.State a, Wheel.State b) => w.Feed(new Dictionary<string, Wheel.State> { ["044F:B66E"] = a, ["1234:5678"] = b });
        Two(S(), S(y: 32768)); w.Next();
        Two(S(x: 0), S(y: 32768)); w.Next();
        Two(S(x: 65535), S(y: 32768)); w.Next();
        Two(S(), S(y: 0)); w.Next();
        Two(S(), S(y: 0));
        check(!w.Next(), "wheel: the brake can't be the gas again");
        Two(S(), S(y: 65535));
        check(w.Next() && w.Result() == "dev=044F:B66E;ped=1234:5678;s=0,0,32768,65535;g=1.1,32768,0;b=1.1,32768,65535", "wheel: separate pedals on one axis: " + w.Result());

        check(Wheel.EnvValue("", 100, 60) is null && Wheel.EnvValue("dev=1:2", 150, 300) == "dev=1:2;sens=150;dz=20;ffb=100", "wheel: value for the DLL");
        Wheel.SetForNextLaunch("x");
        ModMenu.SetForNextLaunch(false);
        check(Environment.GetEnvironmentVariable(Wheel.EnvVar) is null, "wheel: the next game without the wheel doesn't inherit it");
    }
}
