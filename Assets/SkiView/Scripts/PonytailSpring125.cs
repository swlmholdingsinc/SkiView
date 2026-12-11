using UnityEngine;
namespace SkiView
{
    // r6b6: subtle 1-bone G-load spring tilt on the ponytail during turns (lean -> damped roll offset)
    public class PonytailSpring125 : MonoBehaviour
    {
        public float gain = 0.35f, maxDeg = 14f, k = 60f, damp = 9f;
        SkiViewGame g; Quaternion rest; float ang, vel; bool init;
        void LateUpdate()
        {
            if (!init) { rest = transform.localRotation; g = FindFirstObjectByType<SkiViewGame>(); init = true; }
            if (g == null) return;
            float target = Mathf.Clamp(-g.LeanDeg * gain, -maxDeg, maxDeg);
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            vel += (k * (target - ang) - damp * vel) * dt; ang += vel * dt;
            transform.localRotation = rest * Quaternion.Euler(0f, 0f, ang);
        }
    }
}
