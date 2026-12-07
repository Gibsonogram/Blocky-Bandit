// SteelCrate is a Crate that is built to survive the hazards that consume an ordinary one.
//
// Movement is inherited untouched: it commits its tile like any crate, is pushed and bumped
// by the same chain, and is swallowed silently by a Hole. What changes is what a hazard can
// do to it, and SteelCrate is IIndestructible, so:
//   - a mine blast or a cannon shell that sweeps its tile passes over it and it survives;
//     the hazard still fires exactly as normal (the mine detonates, the cannon shoots), it
//     just leaves no corpse here;
//   - the beams that walk a lane one tile at a time - MagicMine's arms and Cannon's lane -
//     treat its tile as solid and stop just before it, so a steel crate blocks a beam in
//     that cardinal direction the same way a wall or another cannon does. The basic mine's
//     ring is unchanged: it has no line of sight, so it still detonates around a crate,
//     indestructible or not.
//
// OnDefeat is a no-op as well, so even a path that forgets to test IIndestructible cannot
// remove it: nothing in the game clears it, and a level's layout is fixed wherever one of
// these stands.
//
// Moving it republishes GridOccupancy's structure version, which is how the memoised beams
// rebuild against its new tile.
public class SteelCrate : Crate, IIndestructible
{
    public override void OnDefeat()
    {
        // Indestructible: a blast or beam sweeps this tile and passes over. Nothing to do.
    }
}
