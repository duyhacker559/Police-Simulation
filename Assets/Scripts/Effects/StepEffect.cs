using UnityEngine;

public class StepSound : MonoBehaviour
{

    [SerializeField] public int emitAmount = 1;
    [SerializeField] ParticleSystem particle;
    [SerializeField] AudioSource sound;
    public void Emit()
    {
        particle.Emit(emitAmount);
        sound.Play();
    }
}
