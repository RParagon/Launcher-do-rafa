using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using LauncherDoRafa;

/// <summary>A ligação direta do co-op (CoopDirect), com três PCs de mentira nesta máquina.</summary>
static class CoopTests
{
    private sealed class Pc : IDisposable
    {
        public readonly ConcurrentQueue<(int Via, int Origin, byte[] State)> Got = new();
        public IPEndPoint[] At = [];
        public readonly CoopDirect Link;
        public Pc() => Link = new CoopDirect((v, o, s) => Got.Enqueue((v, o, s)), a => At = a.Select(x => CoopDirect.Parse(x, true)!).ToArray(), loopback: true);
        public void Dispose() => Link.Dispose();
    }

    private static bool Wait(Func<bool> ok, int ms = 5000)
    {
        for (var end = Environment.TickCount64 + ms; Environment.TickCount64 < end; Thread.Sleep(10)) if (ok()) return true;
        return ok();
    }

    public static void Run(Action<bool, string> check)
    {
        foreach (var bad in new[] { null, "", "x", "1.2.3.4", "1.2.3.4:80", "127.0.0.1:5000", "0.0.0.0:5000", "224.0.0.1:5000", "255.255.255.255:5000", "169.254.1.1:5000", "[::1]:5000", "[fe80::1]:5000", "[ff02::1]:5000" })
            check(CoopDirect.Parse(bad) is null, $"co-op: endereço recusado: {bad}");
        check(CoopDirect.Parse("192.168.0.5:50000")?.ToString() == "192.168.0.5:50000", "co-op: endereço da rede local");
        check(CoopDirect.Parse("[2804:14c::7]:50000")?.ToString() == "[2804:14c::7]:50000", "co-op: endereço IPv6");
        check(CoopDirect.Parse("[::ffff:8.8.4.4]:50000")?.ToString() == "8.8.4.4:50000", "co-op: IPv4 escrito como IPv6");

        // o exemplo do RFC 5769 (2.2): 192.0.2.1, porta 32853
        var stun = Convert.FromHexString("0101000c2112a442b7e7a701bc34d686fa87dfae" + "002000080001a147e112a643");
        check(CoopDirect.ReadStun(stun)?.ToString() == "192.0.2.1:32853", "co-op: resposta do STUN");
        check(CoopDirect.ReadStun(stun.AsSpan(0, 26)) is null, "co-op: resposta do STUN cortada");

        using var host = new Pc();
        using var ana = new Pc();
        using var bia = new Pc();
        check(Wait(() => host.At.Length == 1 && ana.At.Length == 1 && bia.At.Length == 1), "co-op: cada PC conta o próprio endereço");
        byte[] ka = RandomNumberGenerator.GetBytes(32), kb = RandomNumberGenerator.GetBytes(32);
        // como atrás de um roteador: o anfitrião não sabe o endereço da Bia, só ela o dele
        host.Link.SetPeers(true, [new(1, ka, ana.At), new(2, kb, [])]);
        check(!host.Link.Send(1, 0, new byte[576]), "co-op: sem ligação, o estado não vai (o servidor leva)");
        ana.Link.SetPeers(false, [new(0, ka, host.At)]);
        bia.Link.SetPeers(false, [new(0, kb, host.At)]);
        check(Wait(() => host.Link.Up(1) && host.Link.Up(2) && ana.Link.Up(0) && bia.Link.Up(0)), "co-op: os três se ligam");

        var state = RandomNumberGenerator.GetBytes(576);
        check(host.Link.Send(1, 2, state) && Wait(() => !ana.Got.IsEmpty), "co-op: o estado chega");
        check(ana.Got.TryDequeue(out var g) && g.Via == 0 && g.Origin == 2 && g.State.SequenceEqual(state), "co-op: o estado chega inteiro, com o dono certo");
        check(ana.Link.Send(0, 1, state) && Wait(() => !host.Got.IsEmpty) && host.Got.TryDequeue(out g) && g.Via == 1, "co-op: o anfitrião sabe quem mandou");
        check(bia.Got.IsEmpty, "co-op: o estado da Ana não vai sozinho para a Bia");

        // um estranho com o endereço, sem a chave; e um pacote gravado e mandado de novo
        using (var bad = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
        {
            var fake = new byte[606];
            BinaryPrimitives.WriteUInt32LittleEndian(fake, 0x3150444C);
            BinaryPrimitives.WriteUInt64LittleEndian(fake.AsSpan(4), ulong.MaxValue);
            for (var i = 0; i < 50; i++) { RandomNumberGenerator.Fill(fake.AsSpan(12)); bad.Send(fake, fake.Length, host.At[0]); bad.Send(fake, i, host.At[0]); }
            Thread.Sleep(150);
            check(host.Got.IsEmpty && host.Link.Up(1) && host.Link.Up(2), "co-op: lixo na porta não entra nem derruba");
        }
        using (var tap = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
        {
            // a Ana passa a falar com um "fio" no meio, que grava e repete cada pacote 3 vezes
            using var caio = new Pc();
            check(Wait(() => caio.At.Length == 1), "co-op: o quarto PC");
            var kc = RandomNumberGenerator.GetBytes(32);
            host.Link.SetPeers(true, [new(1, ka, ana.At), new(2, kb, []), new(3, kc, [])]);
            caio.Link.SetPeers(false, [new(0, kc, [(IPEndPoint)tap.Client.LocalEndPoint!])]);
            using var stop = new CancellationTokenSource();
            var wire = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        var r = await tap.ReceiveAsync(stop.Token);
                        if (r.RemoteEndPoint.Equals(host.At[0])) await tap.SendAsync(r.Buffer, caio.At[0], stop.Token);
                        else for (var i = 0; i < 3; i++) await tap.SendAsync(r.Buffer, host.At[0], stop.Token);
                    }
                }
                catch (OperationCanceledException) { }
            });
            check(Wait(() => host.Link.Up(3) && caio.Link.Up(0)), "co-op: a ligação fecha com um roteador no meio");
            for (var i = 0; i < 20; i++) { caio.Link.Send(0, 3, state); Thread.Sleep(5); }
            Thread.Sleep(150);
            check(host.Got.Count == 20, $"co-op: pacote repetido não conta ({host.Got.Count})");
            check(host.Link.Up(1) && host.Link.Up(2), "co-op: quem já estava ligado continua quando entra mais um");
            stop.Cancel();
            wire.Wait();
        }

        // a Ana virou a anfitriã (o outro saiu): ligação nova, com outra chave
        var k2 = RandomNumberGenerator.GetBytes(32);
        host.Link.SetPeers(true, []);
        check(!host.Link.Up(1), "co-op: quem saiu da lista cai na hora");
        ana.Link.SetPeers(true, [new(2, k2, bia.At)]);
        bia.Link.SetPeers(false, [new(1, k2, ana.At)]);
        check(Wait(() => ana.Link.Up(2) && bia.Link.Up(1)), "co-op: a sala continua com outro anfitrião");
        ana.Dispose();
        check(Wait(() => !bia.Link.Up(1), 6000), "co-op: PC desligado é percebido");
    }
}
