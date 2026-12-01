// TEMPORARY until the structures branch is merged.
using Godot;
namespace NF;
public static class StructureBuilder
{
    public static Node3D BuildSettlement(Settlement s, WorldMap w) => null;
    public static Node3D BuildPoi(Poi p, WorldMap w) => null;
}
public static class Props { public static Node3D Make(string id, uint seed = 0) => new Node3D(); }
