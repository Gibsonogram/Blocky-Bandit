using System.Collections.Generic;
using UnityEngine;

// Draws the MagicMine's cross-shaped detonation across every tile its beam reached.
//
// The beam length is decided at detonation time (each arm stops at the first collision
// tile), so the pattern cannot be baked into a fixed sprite. It is drawn as a handful of
// pieces: one burst on the mine's own tile plus one strip per arm (each strip a single tiled
// SpriteRenderer that repeats the band pose once per tile) and one back-blast cap on each
// arm's last tile - the same pixels the old one-renderer-per-tile stamping drew. Everything
// is cloned from a template renderer so sorting, material and colour stay editable in the
// Inspector.
//
// The cost is deliberately independent of the beam length. Stamping a renderer per tile
// meant a full-length beam instantiated 240 GameObjects and 240 SpriteRenderers inside a
// single detonation frame, then rebuilt 240 sprite meshes on every animation frame; on a
// chained blast that hitch is repeated per mine. At most nine renderers draw the same cross
// (centre + four arms + the four back-blast caps those arms terminate in).
//
// Frame order is small -> large -> small. The centre tile uses the burst pose; the arms
// use the band pose, rotated 90 degrees on the vertical arms; each arm's far tile gets the
// shared back-blast cap (BeamFx), turned to point the blast out along that arm.
//
// The whole effect runs for 'duration' and then destroys its own GameObject, so the mine
// that spawned it does not need to track it.
public class MagicMineBoomFX : MonoBehaviour
{
    // Frame count is fixed at three; the arrays are indexed by frame.
    private const int FrameCount = 3;

    // Centre plus the four arms: the most strips a cross can ever need. Each arm also stamps
    // a back-blast cap, held separately in endRenderers.
    private const int MaxPieces = 1 + 4;

    [Header("Frames (small, large, small)")]
    [SerializeField] private Sprite[] centerFrames = new Sprite[FrameCount];
    [SerializeField] private Sprite[] armFrames = new Sprite[FrameCount];

    [Header("End Frames (thin, thick, thin)")]
    [Tooltip("Back-blast cap drawn on each arm's last tile, turned to face that arm. The art " +
             "is authored blast-down, so the downward arm needs no rotation.")]
    [SerializeField] private Sprite[] endFrames = new Sprite[FrameCount];

    [Header("Timing")]
    // Matches ExplodeClip, the basic mine's explosion, so both blasts read as one event.
    [Tooltip("Total lifetime in seconds.")]
    [SerializeField] private float duration = 0.21666667f;

    // Relative time per frame: small, large, small. The middle (large) frame is given a
    // little more time so the widest pose registers before it snaps back. Weights are
    // normalised, so they can be any positive numbers and the total stays 'duration'.
    [Tooltip("Relative hold time per frame. Normalised, so only the ratios matter.")]
    [SerializeField] private float[] frameWeights = { 0.3f, 0.4f, 0.3f };

    [Header("Rendering")]
    // Kept inactive on the prefab; cloned once per cross piece (centre + each arm). Supplies
    // sorting layer, order, material and colour so the effect stays configurable without
    // touching code.
    [SerializeField] private SpriteRenderer tileTemplate;

    private readonly List<SpriteRenderer> centerRenderers = new();
    private readonly List<SpriteRenderer> armRenderers = new();
    // One back-blast cap per arm, in the same order as armRenderers.
    private readonly List<SpriteRenderer> endRenderers = new();

    // Arm strips are re-sized on every frame change (the poses can be different sizes), so
    // each strip remembers the reach it was built for. A strip's length is its tile count.
    private readonly List<int> armLengths = new();
    private float elapsed;
    private int currentFrame = -1;
    private bool built;

    // Builds the cross at the given tiles. Called by MagicMine before it destroys itself,
    // so this object must already be parented at the mine's position in world space.
    public void Show(Vector2Int origin, IEnumerable<Vector2Int> beamTiles)
    {
        // Guard against a second call building a duplicate cross on top of the first.
        if (built) return;

        if (tileTemplate == null)
        {
            Debug.LogWarning("MagicMineBoomFX: no tileTemplate assigned; nothing to draw.", this);
            return;
        }
        built = true;

        // Reduce the tile set to how far each arm reaches: the beam is a cross through the
        // mine, so every tile lies on exactly one arm and that arm's far end is all the
        // geometry needs. This keeps a full-length blast (240 tiles) to a handful of renderers.
        int right = 0, left = 0, up = 0, down = 0;
        foreach (Vector2Int tile in beamTiles)
        {
            int dx = tile.x - origin.x;
            int dy = tile.y - origin.y;
            if (dy == 0 && dx != 0)
            {
                if (dx > right) right = dx;
                if (-dx > left) left = -dx;
            }
            else if (dx == 0 && dy != 0)
            {
                if (dy > up) up = dy;
                if (-dy > down) down = -dy;
            }
        }

        // The mine's own tile is excluded from the beam, so it is stamped separately.
        centerRenderers.Add(Stamp(GridUtils.GridToWorld(origin), Quaternion.identity));

        AddArm(origin, right, Vector2Int.right);
        AddArm(origin, left, Vector2Int.left);
        AddArm(origin, up, Vector2Int.up);
        AddArm(origin, down, Vector2Int.down);

        ApplyFrame(0);
    }

    // One strip per arm. The strip is centred on the arm's midpoint and sized to the arm's
    // length, so a tiled renderer repeats the band pose exactly once per tile - including
    // the half-tile offset that puts the first repeat in the first tile. Vertical arms use
    // the same sprite turned on its side; Tiled draw mode makes the strip's local X the
    // repeat axis, so the rotation is all that changes.
    private void AddArm(Vector2Int origin, int length, Vector2Int direction)
    {
        if (length <= 0 || armRenderers.Count >= MaxPieces - 1) return;

        Vector3 center = GridUtils.GridToWorld(origin)
                         + new Vector3(direction.x, direction.y, 0f) * (0.5f + length * 0.5f);
        Quaternion rotation = direction.x != 0
            ? Quaternion.identity
            : Quaternion.Euler(0f, 0f, 90f);

        SpriteRenderer renderer = Stamp(center, rotation);
        // A sprite must be present before a draw mode can be chosen, and the size only
        // applies once the renderer is tiled; order matters here.
        Sprite sprite = BeamFx.FrameSprite(armFrames, 0);
        renderer.sprite = sprite;
        renderer.drawMode = SpriteDrawMode.Tiled;
        renderer.tileMode = SpriteTileMode.Continuous;
        renderer.size = BeamFx.TiledSize(sprite, length);

        armRenderers.Add(renderer);
        armLengths.Add(length);

        // The arm's far tile is where the beam meets whatever stopped it, so it gets the
        // back-blast cap, turned to point the blast outward along the arm.
        Vector3 endPosition = GridUtils.GridToWorld(origin + direction * length);
        SpriteRenderer cap = Stamp(endPosition, BeamFx.EndCapRotation(direction));
        // Draw the cap over the arm band it terminates; equal layer/order would be ambiguous.
        cap.sortingOrder++;
        endRenderers.Add(cap);
    }

    private SpriteRenderer Stamp(Vector3 worldPosition, Quaternion rotation)
    {
        SpriteRenderer renderer = Instantiate(tileTemplate, worldPosition, rotation, transform);
        renderer.gameObject.SetActive(true);
        renderer.sprite = null;
        return renderer;
    }

    private void Update()
    {
        elapsed += Time.deltaTime;

        float progress = duration > 0f ? Mathf.Clamp01(elapsed / duration) : 1f;
        // Shared with the cannon beam, so both run the same small/large/small beats. The -1
        // guard (empty weight list) keeps the first pose on screen instead of clearing it.
        int frame = BeamFx.PhaseIndex(progress, frameWeights);
        ApplyFrame(frame < 0 ? 0 : frame);

        if (elapsed >= duration)
            Destroy(gameObject);
    }

    // Only touches the renderers when the frame actually changes, so a long beam costs a
    // handful of sprite assignments rather than one per tile per frame.
    private void ApplyFrame(int frame)
    {
        if (frame == currentFrame) return;
        currentFrame = frame;

        Sprite centerSprite = BeamFx.FrameSprite(centerFrames, frame);
        foreach (SpriteRenderer renderer in centerRenderers)
            if (renderer != null) renderer.sprite = centerSprite;

        Sprite armSprite = BeamFx.FrameSprite(armFrames, frame);
        for (int i = 0; i < armRenderers.Count; i++)
        {
            SpriteRenderer renderer = armRenderers[i];
            if (renderer == null) continue;
            renderer.sprite = armSprite;

            // Poses can differ in size, and a tiled strip's length is in world units, so
            // re-size it whenever the sprite changes to keep one repeat per tile.
            if (i < armLengths.Count)
                renderer.size = BeamFx.TiledSize(armSprite, armLengths[i]);
        }

        // Each arm's back-blast cap shares the same beats, so the whole cross - bands and the
        // blasts they terminate in - stays in step.
        Sprite endSprite = BeamFx.FrameSprite(endFrames, frame);
        foreach (SpriteRenderer renderer in endRenderers)
            if (renderer != null) renderer.sprite = endSprite;
    }
}