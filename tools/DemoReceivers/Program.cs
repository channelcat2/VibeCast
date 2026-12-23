// Pretends to be receivers on 127.0.0.11 to 127.0.0.16, to try VibeCast with. Start the app with VIBECAST_RECEIVERS=127.0.0.11,127.0.0.12,127.0.0.13,127.0.0.14,127.0.0.15,127.0.0.16.
// Prints what arrives. Ends with Enter, or after the seconds given.
using System.Net;
using DemoReceivers;
using VibeCast.Core;

IPAddress At(int n) => IPAddress.Parse("127.0.0." + n);
var denon = new FakeDenon(At(11), DenonKind.Port);
var yamaha = new FakeYamaha(At(12), 8012);
var onkyo = new FakeOnkyo(At(13), OnkyoKind.Port, OnkyoKind.Port);
var pioneer = new FakePioneer(At(14), PioneerKind.Port);
_ = new FakeUpnp(At(11), "Denon", "*AVR-X2100W", "Living Room", port: 1900);
_ = new FakeUpnp(At(12), "Yamaha Corporation", "RX-V479", "Den", FakeUpnp.Yamaha(At(12), 8012), 1900);
_ = new FakeUpnp(At(14), "PIONEER CORPORATION", "VSX-1120", "Bedroom", port: 1900);
var sonos = new FakeSpeaker(At(15), "Sonos, Inc.", "Sonos Beam", "Cinema", true, UpnpKind.SonosPort);
var bar = new FakeSpeaker(At(16), "Sony Corporation", "HT-A7000", "", false);
_ = new FakeUpnp(At(15), "", "", "", port: 1900, elsewhere: sonos.Page);
_ = new FakeUpnp(At(16), "", "", "", port: 1900, elsewhere: bar.Page);
Console.WriteLine("ready");
if (args.Length > 0) await Task.Delay(int.Parse(args[0]) * 1000); else Console.ReadLine();
foreach (var (name, r) in new (string, FakeReceiver)[] { ("Denon", denon), ("Yamaha", yamaha), ("Onkyo", onkyo), ("Pioneer", pioneer), ("Sonos", sonos), ("Soundbar", bar) })
    Console.WriteLine($"{name}: volume {r.Volume}, muted {r.Muted}, on {r.On}, input {r.Input}, sound {r.Sound}\n  {string.Join(" ", r.Texts)}");
