# Biome vegetation pack

24 species, two individually grown forms per species, and two levels of detail per form. Each GLB is self-contained and uses standard glTF 2.0 materials. The textures and geometry were generated specifically for the pack.

## Import

Choose a biome folder and import one GLB. The letters A and B identify different specimens. Pair LOD0 and LOD1 files with the same species and letter in your engine's LOD system. Each file contains one static mesh with two material primitives. LOD1 simplifies branch cross-sections and foliage geometry while preserving the branch layout.

Units are meters. The glTF up axis is +Y and the origin is at the plant base. The catalog records each mesh's measured height and triangle count. The field guide shows the A specimens at independent scales.

## Materials

Wood uses a repeating bark texture. Foliage uses a two-sprig RGBA atlas mapped across oriented cards. The near mesh has a shallow central fold and lengthwise bend. Both materials use nonmetallic PBR shading. Preserve the foliage material's double-sided setting, alpha mask, 0.39 cutoff, and vertex colors on import. Enable mipmapping for foliage viewed at a distance. Specimens and LODs of the same species embed identical textures, which can be shared after import.

The meshes are static. Collision, wind animation and LOD switching are configured in the receiving engine. Triangle counts describe mesh complexity. Performance also depends on foliage overdraw, shadow settings and instance density.
