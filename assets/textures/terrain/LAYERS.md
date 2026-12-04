# Terrain texture arrays

Hand-painted ground sets from NoorMD NoorMaterial (Bad Ideas Works), 2 m tiles at 1024 px.
Each PNG is a vertical strip of six 1024x1024 slices, imported as a Texture2DArray (6 vertical slices).

| Slice | Layer | Source set |
|---|---|---|
| 0 | meadow | `ground_11_moss` |
| 1 | forest floor | `ground_07_forest_floor` |
| 2 | dirt | `ground_02_dirt` |
| 3 | rock (triplanar) | `cliff_01_general_rock` |
| 4 | shore | `ground_05_river_bed` |
| 5 | snow | `ground_13_snow` |

`terrain_albedo_array.png`: sRGB albedo, alpha = height (0..1 over the set's own range).
`terrain_normal_array.png`: OpenGL (+Y) tangent-space normals.
Rebuild: `python tools/terrain_textures.py` (source path at the top of the script).
