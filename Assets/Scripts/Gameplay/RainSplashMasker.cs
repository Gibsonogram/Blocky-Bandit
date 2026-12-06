using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

// Culls the rain splash on the tiles that read as "vertical space" in a level.
//
// The rain (Assets/Game/Prefabs/Atmosphere/Rain.prefab) spawns its splash as a Death sub-emitter,
// so it appears wherever a raindrop's lifetime ends - including over wall faces, where it looks
// wrong. Unity has no per-layer switch for that, so this builds a stencil mask instead: for each
// column that contains BackgroundFront art it takes the first collision tile whose cell below is
// empty (the exposed face of a raised block), stamps those tiles with Custom/RainSplashCullMask,
// and puts a Custom/RainSplash material on the splash so it never draws on them.
//
// Everything is installed once per level load and torn down with the scene, so no scene or prefab
// needs to change. The work is O(tiles in the background columns) at load time, not per frame;
// per frame the mask redraws only the handful of flagged tiles.
public static class RainSplashMasker
{
    public const string CullMaskMaterialResource = "RainSplashCullMask";
    public const string SplashMaterialResource = "RainSplash";

    private const string BackgroundFrontTilemapName = "BackgroundFront";
    private const string CullMaskName = "RainSplashCullMask";
    private const string SplashParticleName = "rainSplash";

    private static GameObject cullMask;

    // Called by AtmosphereManager once the atmosphere (rain) has been instantiated for a level.
    // A null or splash-less atmosphere just clears any mask left from the previous level.
    public static void Apply(GameObject atmosphereInstance)
    {
        DestroyMask();

        if (atmosphereInstance == null || GridSettings.Instance == null)
            return;

        ParticleSystemRenderer splash = FindSplashRenderer(atmosphereInstance);
        Tilemap collision = GridSettings.CollisionTilemap;
        Tilemap background = FindBackgroundFrontTilemap();
        if (splash == null || collision == null || background == null)
            return;

        Material cullMaterial = Resources.Load<Material>(CullMaskMaterialResource);
        Material splashMaterial = Resources.Load<Material>(SplashMaterialResource);
        if (cullMaterial == null || splashMaterial == null)
            return;

        // Mask sorts directly under the splash so the stencil is in place before it renders.
        BuildMask(collision, background, cullMaterial, splash.sortingLayerID, splash.sortingOrder - 1);

        // Only swap when there is something to cull, so a level with none keeps the material the
        // prefab ships with.
        if (cullMask != null && splash.sharedMaterial != splashMaterial)
            splash.sharedMaterial = splashMaterial;
    }

    // The rule: in every column that holds background-front art, the first collision tile found
    // scanning down whose cell below has no collision is a "vertical" tile.
    private static void BuildMask(Tilemap collision, Tilemap background, Material material, int sortingLayerId, int sortingOrder)
    {
        HashSet<int> columns = CollectColumns(background);
        if (columns.Count == 0)
            return;

        BoundsInt bounds = collision.cellBounds;
        int top = bounds.yMax - 1;
        int bottom = bounds.yMin;

        List<Vector3Int> cells = new List<Vector3Int>();
        foreach (int x in columns)
        {
            for (int y = top; y >= bottom; y--)
            {
                Vector3Int cell = new Vector3Int(x, y, 0);
                if (!collision.HasTile(cell))
                    continue;
                if (collision.HasTile(new Vector3Int(x, y - 1, 0)))
                    continue;

                cells.Add(cell);
                break;
            }
        }

        if (cells.Count == 0)
            return;

        Transform grid = collision.transform.parent != null ? collision.transform.parent : GridSettings.Instance.transform;

        GameObject maskObject = new GameObject(CullMaskName);
        maskObject.layer = collision.gameObject.layer;
        maskObject.transform.SetParent(grid, false);

        Tilemap mask = maskObject.AddComponent<Tilemap>();
        // Share the collision tilemap's placement so the flagged cells line up with the terrain art.
        mask.tileAnchor = collision.tileAnchor;
        mask.orientation = collision.orientation;

        TilemapRenderer renderer = maskObject.AddComponent<TilemapRenderer>();
        renderer.sharedMaterial = material;
        renderer.sortingLayerID = sortingLayerId;
        renderer.sortingOrder = sortingOrder;

        // Reuse the level's own tiles so the stencil footprint matches the painted pixels exactly.
        int count = cells.Count;
        Vector3Int[] positions = new Vector3Int[count];
        TileBase[] tiles = new TileBase[count];
        for (int i = 0; i < count; i++)
        {
            positions[i] = cells[i];
            tiles[i] = collision.GetTile(cells[i]);
        }
        mask.SetTiles(positions, tiles);

        cullMask = maskObject;
    }

    private static HashSet<int> CollectColumns(Tilemap background)
    {
        HashSet<int> columns = new HashSet<int>();
        BoundsInt bounds = background.cellBounds;

        foreach (Vector3Int cell in bounds.allPositionsWithin)
        {
            if (background.HasTile(cell))
                columns.Add(cell.x);
        }

        return columns;
    }

    private static Tilemap FindBackgroundFrontTilemap()
    {
        Tilemap[] tilemaps = GridSettings.Instance.GetComponentsInChildren<Tilemap>(true);
        foreach (Tilemap tilemap in tilemaps)
        {
            if (tilemap.gameObject.name == BackgroundFrontTilemapName)
                return tilemap;
        }

        return null;
    }

    private static ParticleSystemRenderer FindSplashRenderer(GameObject atmosphereInstance)
    {
        ParticleSystemRenderer[] renderers = atmosphereInstance.GetComponentsInChildren<ParticleSystemRenderer>(true);
        foreach (ParticleSystemRenderer renderer in renderers)
        {
            if (renderer.gameObject.name.IndexOf(SplashParticleName, StringComparison.OrdinalIgnoreCase) >= 0)
                return renderer;
        }

        return null;
    }

    private static void DestroyMask()
    {
        if (cullMask != null)
            UnityEngine.Object.Destroy(cullMask);

        cullMask = null;
    }
}
