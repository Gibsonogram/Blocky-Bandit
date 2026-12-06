using UnityEngine;

public class AtmosphereManager : MonoBehaviour
{
    public static AtmosphereManager Instance {get; private set; }

    private GameObject currentInstance;
    
    void Awake()
    {
        Instance = this;
    }

    public void SetAtmosphere(GameObject prefab)
    {
        ParticleSystem staleParticleSystem = GetComponentInChildren<ParticleSystem>();
        if (staleParticleSystem != null)
            Destroy(staleParticleSystem);

        currentInstance = prefab != null ? Instantiate(prefab, this.transform) : null;

        // The rain's splash is a Death sub-emitter, so it can land on the world's wall faces. The
        // masker hides it there; it is a no-op for any atmosphere without a rainSplash system.
        RainSplashMasker.Apply(currentInstance);
    } 
    

}
