using System.Collections.Generic;
using UnityEngine;

// Draws a cannon's firing lane in three parts, matching the direction-specific art:
//   - the muzzle pose on the tile the cannon's art occupies (_0 on the first small beat, _1
//     on the large beat, then _0 again),
//   - the shared MagicMine band tiled down every other lane tile, horizontal for a sideways
//     shot and rotated vertical for an up/down shot, and
//   - the shared back-blast cap on the lane's last tile, turned to face the shot.
//
// Like MagicMineBoomFX the cost is independent of lane length: one renderer each for the
// muzzle, the band and the cap, however long the lane is. The effect owns its own lifetime and
// destroys its own GameObject, so the cannon that spawned it does not need to track it.
public class CannonBeamFX : MonoBehaviour
{
    [Header("Band Frames (small, large, small)")]
    [Tooltip("Shared lane band, tiled once per tile. These are the poses MagicMineBoomFX uses " +
             "for its arms, so a cannon shot and a mine blast read as the same event.")]
    [SerializeField] private Sprite[] bandFrames = new Sprite[3];

    [Header("End Frames (thin, thick, thin)")]
    [Tooltip("Back-blast cap drawn on the lane's last tile, turned to face the shot. The art " +
             "is authored blast-down, so a downward shot needs no rotation.")]
    [SerializeField] private Sprite[] endFrames = new Sprite[3];

    // Relative time per frame: small, large, small. Matches MagicMineBoomFX. The muzzle
    // follows these same beats, so this is the single timeline for the whole effect.
    [Tooltip("Relative hold time per band frame. Normalised, so only the ratios matter.")]
    [SerializeField] private float[] bandFrameWeights = { 0.3f, 0.4f, 0.3f };

    [Header("Timing")]
    // Matches MagicMineBoomFX and ExplodeClip, so every blast reads as one event.
    [Tooltip("Total lifetime in seconds.")]
    [SerializeField] private float duration = 0.21666667f;

    [Header("Rendering")]
    // Kept inactive on the prefab; cloned once for the muzzle and once for the band. Supplies
    // sorting layer, order, material and colour so the effect stays configurable in the
    // Inspector.
    [SerializeField] private SpriteRenderer tileTemplate;

    private SpriteRenderer muzzleRenderer;
    private SpriteRenderer bandRenderer;
    private SpriteRenderer endRenderer;
    private Sprite[] muzzleFrames;
    private int bandLength;
    private bool bandVertical;
    private float elapsed;
    private int bandFrame = -1;
    private int muzzleFrame = -1;
    private int endFrame = -1;
    private bool built;

    // origin is the tile the cannon's visual occupies; direction is the beam's travel
    // direction and laneTiles is the set the danger overlay paints (so the band ends exactly
    // where the lane stops). The muzzle covers origin itself; the band starts on the next tile.
    public void Show(Vector2Int origin, Vector2Int direction, IEnumerable<Vector2Int> laneTiles,
                     Sprite[] muzzle)
    {
        // Guard against a second call building a duplicate beam on top of the first.
        if (built) return;

        if (tileTemplate == null)
        {
            Debug.LogWarning("CannonBeamFX: no tileTemplate assigned; nothing to draw.", this);
            return;
        }
        built = true;
        muzzleFrames = muzzle;

        // The lane is one straight run, so the band only needs its length: everything past the
        // muzzle tile is covered by a single tiled strip.
        int length = 0;
        foreach (Vector2Int tile in laneTiles)
        {
            int along = (tile.x - origin.x) * direction.x + (tile.y - origin.y) * direction.y;
            if (along > 0) length++;
        }
        bandLength = length;
        bandVertical = direction.x == 0;

        muzzleRenderer = Stamp(GridUtils.GridToWorld(origin), Quaternion.identity);

        if (bandLength > 0)
        {
            // Centred on the strip's midpoint, so the first repeat lands in the first band tile
            // and the last in the far end of the lane.
            Vector3 center = GridUtils.GridToWorld(origin)
                             + new Vector3(direction.x, direction.y, 0f) * (0.5f + bandLength * 0.5f);
            Quaternion rotation = bandVertical ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.identity;

            bandRenderer = Stamp(center, rotation);
            Sprite band = BeamFx.FrameSprite(bandFrames, 0);
            // A sprite must be present before a draw mode can be chosen, and the size only
            // applies once the renderer is tiled; order matters here.
            bandRenderer.sprite = band;
            bandRenderer.drawMode = SpriteDrawMode.Tiled;
            bandRenderer.tileMode = SpriteTileMode.Continuous;
            bandRenderer.size = BeamFx.TiledSize(band, bandLength);

            // The back-blast cap sits on the lane's last tile, turned to face the shot, so the
            // beam visibly terminates against whatever stopped it.
            Vector3 endPosition = GridUtils.GridToWorld(origin + direction * bandLength);
            endRenderer = Stamp(endPosition, BeamFx.EndCapRotation(direction));
            // Draw the cap over the band it terminates; equal layer/order would be ambiguous.
            endRenderer.sortingOrder++;
        }

        ApplyFrames(0f);
    }

    private void Update()
    {
        elapsed += Time.deltaTime;

        float progress = duration > 0f ? Mathf.Clamp01(elapsed / duration) : 1f;
        ApplyFrames(progress);

        if (elapsed >= duration)
            Destroy(gameObject);
    }

    // Only touches a renderer when its frame actually changes, so a long lane costs three
    // sprite assignments per frame rather than one per tile.
    //
    // Both pieces follow the band's weighted beats (small -> large -> small). The muzzle has
    // fewer poses than there are beats, so its frame index wraps: _0 on the first small beat,
    // _1 on the large beat, then _0 again as the beam collapses. Driving it from the same
    // timeline - instead of its own even split - is what stops the muzzle still holding the
    // large pose after every other tile has shrunk back.
    private void ApplyFrames(float progress)
    {
        int phase = BeamFx.PhaseIndex(progress, bandFrameWeights);

        int bandCount = bandFrames != null ? bandFrames.Length : 0;
        if (bandRenderer != null && bandCount > 0 && phase >= 0)
        {
            int frame = phase % bandCount;
            if (frame != bandFrame)
            {
                bandFrame = frame;
                Sprite sprite = BeamFx.FrameSprite(bandFrames, frame);
                bandRenderer.sprite = sprite;
                bandRenderer.size = BeamFx.TiledSize(sprite, bandLength);
            }
        }

        int muzzleCount = muzzleFrames != null ? muzzleFrames.Length : 0;
        if (muzzleRenderer != null && muzzleCount > 0 && phase >= 0)
        {
            int frame = phase % muzzleCount;
            if (frame != muzzleFrame)
            {
                muzzleFrame = frame;
                muzzleRenderer.sprite = BeamFx.FrameSprite(muzzleFrames, frame);
            }
        }

        // The end cap shares the band's beats (thin, thick, thin), so the beam and the blast
        // it terminates in stay in step.
        int endCount = endFrames != null ? endFrames.Length : 0;
        if (endRenderer != null && endCount > 0 && phase >= 0)
        {
            int frame = phase % endCount;
            if (frame != endFrame)
            {
                endFrame = frame;
                endRenderer.sprite = BeamFx.FrameSprite(endFrames, frame);
            }
        }
    }

    private SpriteRenderer Stamp(Vector3 worldPosition, Quaternion rotation)
    {
        SpriteRenderer renderer = Instantiate(tileTemplate, worldPosition, rotation, transform);
        renderer.gameObject.SetActive(true);
        renderer.sprite = null;
        return renderer;
    }
}
