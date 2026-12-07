using System.Collections.Generic;
using UnityEngine;

// MagicMine is a Mine whose blast is a cross instead of a ring.
//
// Detonation sweeps its entire row and column, so every actor that shares its horizontal
// or vertical at the moment of the blast is destroyed, however far away it is. Walls end an
// arm, and so does solid scenery (a cannon or a steel crate), which stops it just before its
// tile; crates and other actors do not shield the beam, matching the basic mine's
// no-line-of-sight ring, and static tiles and holes simply let it pass.
//
// Everything else is inherited unchanged, so the ruleset is identical to the basic mine:
//   - it arms when its 8-neighbour ring changes, or when it is pushed;
//   - a hole voids the fuse and consumes it silently, with no detonation;
//   - it takes its turn last (CombatPriority 5) and resolves after every actor has moved;
//   - it chain-detonates when caught by another mine's blast, and its own blast chain-
//     detonates other mines;
//   - it is pushed and bumped like any pushable actor.
//
// The cone is inherited too: the ordinary ring while unarmed, then the beam cross the
// instant it arms, so what the player is shown is always the tile set that is lethal.
public class MagicMine : Mine
{
    // Shared with Cannon, whose beam has no inspector range: both run until a collision tile
    // stops them, and this bound only keeps the walk finite on a map that is open all the way
    // to the edge. It is the default for this mine's own per-instance beamLength.
    public const int DefaultBeamLength = 60;

    [Header("Beam")]
    [Tooltip("Maximum reach of each arm in tiles. Large enough to cross any level; each " +
             "arm stops early at the first collision tile it meets.")]
    [SerializeField] private int beamLength = DefaultBeamLength;

    [Header("Effect")]
    [Tooltip("Beam-shaped detonation prefab. Falls back to the plain burst when unset.")]
    [SerializeField] private GameObject beamEffectPrefab;

    // See BeamTiles(): invalidated by moving (pushed), a beamLength change, or a change to the
    // board's beam-blocking structure (a steel crate pushed into or out of an arm).
    private HashSet<Vector2Int> cachedBeam;
    private Vector2Int cachedBeamOrigin;
    private int cachedBeamLength = -1;
    private int cachedBeamStructure = -1;

    // The arming transition is the moment the lethal footprint changes from ring to cross, but
    // no repaint is needed here: TurnManager refreshes the overlay at the end of the same turn
    // (actor turns are synchronous), so that refresh already reads the armed state. Asking for
    // one here only re-walked every source's cone for a mesh that was replaced in the same
    // frame, before it was ever drawn.
    public override void CollectDangerTiles(IVisionTileSink sink)
    {
        // Unarmed: the inherited ring, exactly like the basic mine.
        if (!IsArmed)
        {
            base.CollectDangerTiles(sink);
            return;
        }

        // Armed: the cross. BeamTiles clips each arm at the first collision tile, so the
        // cone and the blast effect both stop at walls.
        foreach (Vector2Int tile in BeamTiles())
            sink.Add(tile);
    }

    protected override bool ResolveBlast()
    {
        return ResolveBlastAgainst(BeamTiles());
    }

    // The basic mine's burst only covers its own tile, but this blast spans the whole beam,
    // so the effect is told which tiles to draw on. The FX owns its own lifetime.
    protected override void SpawnExplosionEffect()
    {
        if (beamEffectPrefab == null)
        {
            base.SpawnExplosionEffect();
            return;
        }

        GameObject effect = Instantiate(beamEffectPrefab, GridUtils.GridToWorld(GridPosition), Quaternion.identity);
        if (effect.TryGetComponent(out MagicMineBoomFX boom))
            boom.Show(GridPosition, BeamTiles());
    }

    // Row and column through this mine, clipped by walls and solid scenery. Memoised because
    // it is read twice per detonation plus on every vision refresh, and re-walking 240 tiles
    // with a fresh allocation each turn was steady churn. The cache is keyed on the mine's
    // tile, its beamLength and the board's structure version, so it survives an unchanged
    // board and rebuilds the moment a beam-blocking structure (a steel crate) is pushed into
    // or out of an arm. Callers must treat the returned set as read-only.
    private HashSet<Vector2Int> BeamTiles()
    {
        if (cachedBeam != null && cachedBeamOrigin == GridPosition && cachedBeamLength == beamLength
            && cachedBeamStructure == GridOccupancy.StructureVersion)
            return cachedBeam;

        var tiles = new HashSet<Vector2Int>();
        Vector2Int origin = GridPosition;

        AddBeamArm(tiles, origin, Vector2Int.right);
        AddBeamArm(tiles, origin, Vector2Int.left);
        AddBeamArm(tiles, origin, Vector2Int.up);
        AddBeamArm(tiles, origin, Vector2Int.down);

        cachedBeam = tiles;
        cachedBeamOrigin = origin;
        cachedBeamLength = beamLength;
        cachedBeamStructure = GridOccupancy.StructureVersion;
        return cachedBeam;
    }

    private void AddBeamArm(HashSet<Vector2Int> tiles, Vector2Int origin, Vector2Int direction)
    {
        for (int i = 1; i <= beamLength; i++)
        {
            Vector2Int scan = origin + direction * i;
            // Same wall test the movement and vision systems use, so the beam agrees with
            // what can actually be walked through.
            if (GridUtils.IsCollisionTile(scan))
                return;

            // Solid scenery (a cannon or a steel crate) stops the arm just before its tile,
            // the same rule Cannon's lane uses: the beam never extends past it in that
            // cardinal direction. Crates and ordinary actors are transparent to it.
            if (GridOccupancy.TryGet(scan, out Component occupant) && occupant is IIndestructible)
                return;

            tiles.Add(scan);
        }
    }
}