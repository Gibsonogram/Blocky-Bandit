using UnityEngine;

// Shared geometry and timing for the magic-beam effects (MagicMineBoomFX's cross and
// CannonBeamFX's lane).
//
// Both walk a beam one tile at a time and draw it as animated tiles on a single beat timeline
// - thin, thick, thin - so every piece of them must agree on exactly the same clock and the
// same tiling maths. Keeping that in one place is what lets the end-cap art (the back-blast
// that terminates a beam) line up with the band it caps.
public static class BeamFx
{
    // Aims the end-cap art along the beam's travel direction. The art is drawn with its
    // back-blast at the bottom, so a beam travelling down uses it unrotated; right, up and
    // left each turn it a quarter turn at a time.
    public static Quaternion EndCapRotation(Vector2Int direction)
    {
        float angle = Mathf.Atan2(direction.x, -direction.y) * Mathf.Rad2Deg;
        return Quaternion.Euler(0f, 0f, angle);
    }

    // Maps normalised progress onto a weighted beat list. Allocation-free: called every frame
    // per effect. Degenerate (all-zero) weights fall back to an even split rather than showing
    // nothing. Returns -1 when there are no beats at all.
    public static int PhaseIndex(float progress, float[] weights)
    {
        if (weights == null || weights.Length == 0) return -1;

        float total = 0f;
        for (int i = 0; i < weights.Length; i++)
            total += WeightAt(weights, i);

        if (total <= 0f)
            return Mathf.Min((int)(progress * weights.Length), weights.Length - 1);

        float accumulated = 0f;
        for (int i = 0; i < weights.Length; i++)
        {
            accumulated += WeightAt(weights, i) / total;
            if (progress < accumulated) return i;
        }

        return weights.Length - 1;
    }

    // Tolerates a short or partly-empty array: the frame simply shows nothing rather than
    // throwing mid-explosion.
    public static Sprite FrameSprite(Sprite[] frames, int frame)
    {
        if (frames == null || frames.Length == 0 || frame < 0) return null;
        return frames[Mathf.Min(frame, frames.Length - 1)];
    }

    // A tiled strip is sized in world units, so 'length' repeats of a one-tile sprite is a
    // strip exactly 'length' tiles long. Derived from the sprite bounds rather than assuming
    // one unit, so re-imported art at a different scale still lines up with the grid.
    public static Vector2 TiledSize(Sprite sprite, int length)
    {
        float width = sprite != null ? Mathf.Max(sprite.bounds.size.x, 0.0001f) : 1f;
        float height = sprite != null ? Mathf.Max(sprite.bounds.size.y, 0.0001f) : 1f;
        return new Vector2(width * length, height);
    }

    private static float WeightAt(float[] weights, int frame)
    {
        if (weights == null || frame >= weights.Length) return 1f;
        return Mathf.Max(0f, weights[frame]);
    }
}
