using Godot;
namespace NF;
public partial class Main : Node
{
    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        if (System.Array.IndexOf(args, "--worldpreview") >= 0)
        {
            var w = WorldGen.Generate();
            MapRender.Render(w, 1024, true).SavePng("user://world_preview.png");
            GD.Print("saved ", ProjectSettings.GlobalizePath("user://world_preview.png"));
            GetTree().Quit();
        }
        int si = System.Array.IndexOf(args, "--shot");
        if (si >= 0)
        {
            float F(int k, float d) => args.Length > si + k && float.TryParse(args[si + k], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : d;
            var shot = new DevShot { X = F(1, 5200), Z = F(2, 13600), Yaw = F(3, 0), Pitch = F(4, -5), Hour = F(5, 10), Height = F(6, 2), SeasonDay = (int)F(7, 0), WeatherK = (int)F(8, 0) };
            if (args.Length > si + 9) shot.File = args[si + 9];
            AddChild(shot);
        }
    }
}
