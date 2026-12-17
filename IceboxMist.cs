using UnityEngine;

namespace FineDining;

// Container activates this lid for both the owner and observers. The emitters
// stay on the stationary body so the last wisps can outlive the open lid.
internal sealed class IceboxMist : MonoBehaviour
{
    [SerializeField] internal ParticleSystem? Source;

    private void OnEnable()
    {
        if (Source) Source.Play(true);
    }

    private void OnDisable()
    {
        if (!Source) return;
        Source.Stop(true, Source.gameObject.activeInHierarchy
            ? ParticleSystemStopBehavior.StopEmitting
            : ParticleSystemStopBehavior.StopEmittingAndClear);
    }
}
