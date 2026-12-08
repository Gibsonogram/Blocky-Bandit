using UnityEngine;
using UnityEngine.SceneManagement;

// Rain is a world-space particle sheet, not a screen overlay: it has to live inside the level so a
// drop can end somewhere and splash there, and so the sheet stays put while the camera moves.
//
// The problem with baking that into the prefab is that levels are neither the same size nor in the
// same place - world 3 alone spans x -15..10 and y -9..6.5 - so one fixed emitter can only ever
// cover one level, which is exactly why the old rain looked clipped. This measures the level's
// CameraConfiner (the same shape the camera rig confines the view to) and lays the sheet over it: a
// thin birth band above the playable area, drops falling the playable height and dying on the ground
// line, with the prefab's splash system spread along that same line.
//
// It runs once, so the transform, tilt and splash line are all yours afterwards. Only geometry that
// has to follow the level is written here; the look (tint, texture, size, roll) stays on the particle
// system so it can be tuned in the prefab's inspector like any other effect.
[RequireComponent(typeof(ParticleSystem))]
public sealed class RainEmitter : MonoBehaviour
{
    private const string ConfinerName = "CameraConfiner";

    [Header("Fall")]
    [Tooltip("Fall speed in world units per second. With the level height this sets how long a drop lives.")]
    [SerializeField] private float fallSpeed = 9f;

    [Tooltip("Sideways drift in world units per second. Positive blows the rain to the right.")]
    [SerializeField] private float windSpeed = 1.5f;

    [Header("Sheet")]
    [Tooltip("Extra width past the playable area, so wind and tilt never leave a dry edge.")]
    [SerializeField] private float widthMargin = 4f;

    [Tooltip("How far above the top of the playable area drops are born.")]
    [SerializeField] private float birthHeight = 1.5f;

    [Tooltip("Thickness of the birth band. Thin bands read as rain entering from off screen.")]
    [SerializeField] private float bandThickness = 0.25f;

    [Tooltip("Where drops die, measured up from the bottom of the playable area. This is the splash line.")]
    [SerializeField] private float groundInset = 0.5f;

    [Tooltip("Drops per second per world unit of sheet width, so wide levels get more rain, not thinner rain.")]
    [SerializeField] private float dropsPerUnitWidth = 5f;

    [Header("Placement")]
    [Tooltip("Nudges the fitted sheet, in world units.")]
    [SerializeField] private Vector2 worldOffset;

    [Tooltip("Z tilt of the sheet. The birth band and the splash line both follow it.")]
    [SerializeField] private float tiltDegrees;

    [Tooltip("Sheet size used when the level has no CameraConfiner to measure.")]
    [SerializeField] private Vector2 fallbackSize = new Vector2(20f, 12f);

    [Header("Splash")]
    [Tooltip("Splash system that plays along the ground line, where the drops die. Leave empty for dry rain.")]
    [SerializeField] private ParticleSystem splash;

    [Tooltip("Fraction of drops that splash. The splashes are spread over the whole ground line.")]
    [Range(0f, 1f)]
    [SerializeField] private float splashShare = 0.35f;

    private ParticleSystem rain;

    private void Awake()
    {
        rain = GetComponent<ParticleSystem>();
    }

    private void Start()
    {
        Vector2 size = MeasurePlayableArea(out Vector2 centre);
        if (size.x < 1f || size.y < 1f)
            size = fallbackSize;

        float halfHeight = size.y * 0.5f;
        float birthY = centre.y + halfHeight + birthHeight;
        float groundY = centre.y - halfHeight + groundInset;
        float fallDistance = Mathf.Max(0.1f, birthY - groundY);
        float width = size.x + widthMargin * 2f;

        transform.position = new Vector3(centre.x + worldOffset.x, birthY + worldOffset.y, transform.position.z);
        transform.rotation = Quaternion.Euler(0f, 0f, tiltDegrees);

        ParticleSystem.MainModule main = rain.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startSpeed = 0f;
        main.startLifetime = fallDistance / Mathf.Max(0.01f, fallSpeed);

        ParticleSystem.ShapeModule shape = rain.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Rectangle;
        shape.scale = new Vector3(width, bandThickness, 1f);
        shape.position = Vector3.zero;
        shape.rotation = Vector3.zero;

        // World space, so wind is world wind: tilting the sheet slants the birth band, it does not
        // also swing the direction the drops travel.
        ParticleSystem.VelocityOverLifetimeModule velocity = rain.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = windSpeed;
        velocity.y = -fallSpeed;
        velocity.z = 0f;

        ParticleSystem.EmissionModule emission = rain.emission;
        emission.rateOverTime = width * dropsPerUnitWidth;

        Prefill(width, main.startLifetime.constant, birthY, groundY);
        PlaceSplash(centre.x, groundY, width, main.startLifetime.constant);

        // Prefilling does not start the system, and the sheet has to keep raining after the first
        // generation of drops falls out of the level.
        rain.Play(true);
    }

    // Drops all die on the same line, so the splash belongs on that line rather than on a per-drop
    // death hook: a death sub-emitter needs a child system that Unity keeps alive, and a system with
    // no emission of its own is stopped, which silently swallows every death. A ground band of the
    // same width emits the same splashes in the same place, and its rate tracks the death rate.
    private void PlaceSplash(float centerX, float groundY, float width, float lifetime)
    {
        if (splash == null)
            return;

        // Drops drift with the wind on the way down, so the splash band is shifted by the drift.
        float drift = windSpeed * lifetime;
        splash.transform.position = new Vector3(centerX + drift * 0.5f, groundY, transform.position.z);
        splash.transform.rotation = Quaternion.Euler(0f, 0f, tiltDegrees);

        ParticleSystem.ShapeModule shape = splash.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Rectangle;
        shape.scale = new Vector3(width, 0.05f, 1f);
        shape.position = Vector3.zero;
        shape.rotation = Vector3.zero;

        ParticleSystem.EmissionModule emission = splash.emission;
        emission.rateOverTime = width * dropsPerUnitWidth * Mathf.Clamp01(splashShare);

        splash.Play(true);
    }

    // A single fast-forward cannot do this: ParticleSystem.Simulate is capped per call, so the sheet
    // would still be filling on the first frames of the level. Emitting the drops by hand instead
    // places them along the fall path with exactly the lifetime left to reach the ground line, which
    // is the state the emitter would have reached on its own.
    private void Prefill(float width, float lifetime, float birthY, float groundY)
    {
        int count = Mathf.RoundToInt(width * dropsPerUnitWidth * Mathf.Max(0.01f, lifetime));
        ParticleSystem.EmitParams drop = new ParticleSystem.EmitParams();
        drop.applyShapeToPosition = false;

        float x = transform.position.x;
        for (int i = 0; i < count; i++)
        {
            float fallen = UnityEngine.Random.value;
            drop.position = new Vector3(x + UnityEngine.Random.Range(-width * 0.5f, width * 0.5f),
                                        Mathf.Lerp(birthY, groundY, fallen), transform.position.z);
            drop.startLifetime = Mathf.Max(0.01f, (1f - fallen) * lifetime);
            rain.Emit(drop, 1);
        }
    }

    // The CameraConfiner is a collider in the level scene, so it has to be searched rather than
    // referenced: the atmosphere prefab lives in the Persistent scene and outlives every level.
    private Vector2 MeasurePlayableArea(out Vector2 centre)
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (!scene.isLoaded)
                continue;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Collider2D collider in root.GetComponentsInChildren<Collider2D>(true))
                {
                    if (collider.name != ConfinerName)
                        continue;

                    Bounds bounds = collider.bounds;
                    centre = new Vector2(bounds.center.x, bounds.center.y);
                    return new Vector2(bounds.size.x, bounds.size.y);
                }
            }
        }

        centre = Vector2.zero;
        return Vector2.zero;
    }
}
