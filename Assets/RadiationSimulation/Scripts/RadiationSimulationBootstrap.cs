using UnityEngine;

/// <summary>Attached to the scene camera so the simulation starts reliably in Play Mode.</summary>
public class RadiationSimulationBootstrap : MonoBehaviour
{
    private void Start()
    {
        if (FindObjectOfType<RadiationSimulationController>() != null) return;
        gameObject.AddComponent<RadiationSimulationController>();
    }
}
