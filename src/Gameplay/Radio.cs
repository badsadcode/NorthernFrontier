using System;
using System.Linq;
using Godot;

namespace NF;

/// <summary>Radio sets at towers and weather stations (and the hand radio): forecasts, chatter, distress calls, repairs.</summary>
public static class Radio
{
    public static void Use(Interactable it)
    {
        var st = G.State;
        int poiId = it.Data.ContainsKey("poi") ? it.Int("poi") : NearestPoi(it.GlobalPosition);
        var c = st.Contracts.FirstOrDefault(k => k.Accepted && !k.Done && !k.Failed && k.Type == "radio" && k.TargetPoi == poiId);
        if (c != null)
        {
            if (Inv.Remove("radio_part")) { c.Progress = 1; GameWorld.I.PassTime(40); Audio.Play("hammer", -4); GameWorld.I.Notify("You fit the part. The set crackles back to life. Report back for payment.", true); c.TX = G.World.Settlements[c.Giver].X; c.TZ = G.World.Settlements[c.Giver].Z; return; }
            GameWorld.I.Notify("You need the transmitter part.", false); return;
        }
        Listen(true);
    }
    static int NearestPoi(Vector3 p) => G.World.Pois.OrderBy(x => (x.X - p.X) * (x.X - p.X) + (x.Z - p.Z) * (x.Z - p.Z)).First().Id;

    public static void Listen(bool big)
    {
        var st = G.State; var sky = GameWorld.I.Sky;
        Audio.Play("radio_static", -6);
        var next = (WeatherKind)st.Weather.Next;
        string fc = $"\"…this is Ozyorsk weather. {Climate.WeatherNames[(int)next]} across the territory, temperatures around {sky.Temperature:0} degrees. {(next is WeatherKind.Blizzard or WeatherKind.Storm ? "Stay indoors if you can." : next == WeatherKind.Clear ? "Good hunting weather." : "Dress warm.")}…\"";
        var r = new Rng((uint)(st.Minutes / 60));
        string extra = "";
        if (r.Chance(big ? 0.45f : 0.25f) && GameWorld.I.Encounters.CanDistress()) extra = "\n\n" + GameWorld.I.Encounters.DistressCall();
        else extra = "\n\n" + r.Pick(new[] { "\"…Kedrovka, Kedrovka, the Association meeting is Thursday. Bring your own vodka…\"", "\"…anybody seen Misha's goat? Brown, one horn, answers to Boris…\"", "\"…militia advises: avoid the Black Pine road after dark…\"", "\"…[static]…the ice on Severny is safe near the shore only…\"", "\"…Lesnoy sawmill hiring loggers, three meals a day…\"" });
        Ui.ShowDoc("Radio", fc + extra);
    }
}
