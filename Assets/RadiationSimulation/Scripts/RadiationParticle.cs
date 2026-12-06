using UnityEngine;

public class RadiationParticle : MonoBehaviour
{
    private RadiationSimulationController owner;
    private Vector3 velocity;
    private float energy;
    private float charge;
    private float age;
    private TrailRenderer trail;
    private bool barrierHandled;
    private const float Lifetime = 9f;

    public void Initialize(RadiationSimulationController controller, Vector3 initialVelocity, float initialEnergy, float particleCharge, bool trails)
    {
        owner = controller;
        velocity = initialVelocity;
        energy = initialEnergy;
        charge = particleCharge;
        if (trails) CreateTrail();
    }

    private void CreateTrail()
    {
        trail = gameObject.AddComponent<TrailRenderer>();
        trail.time = 1.15f;
        trail.startWidth = 0.045f;
        trail.endWidth = 0.003f;
        trail.minVertexDistance = 0.025f;
        Shader shader = Shader.Find("Sprites/Default");
        trail.material = new Material(shader);
        trail.startColor = new Color(1f, 0.56f, 0.16f, 0.95f);
        trail.endColor = new Color(1f, 0.25f, 0.05f, 0f);
    }

    private void Update()
    {
        if (owner == null) { Destroy(gameObject); return; }
        if (!owner.IsRunning) return;

        float dt = Mathf.Min(Time.deltaTime, 0.04f);
        age += dt;
        Vector3 magneticB = owner.FieldAt(transform.position);
        // Educational Lorentz model: m=1, F=q(v x B).
        Vector3 acceleration = charge * Vector3.Cross(velocity, magneticB);
        velocity += acceleration * dt;

        Vector3 current = transform.position;
        Vector3 displacement = velocity * dt;
        float distance = displacement.magnitude;
        if (distance > 0.0001f && Physics.SphereCast(current, 0.04f, displacement / distance, out RaycastHit hit, distance, 1 << 8, QueryTriggerInteraction.Collide))
        {
            bool barrier = hit.collider != null && hit.collider.gameObject.name == "Interchangeable barrier";
            if (!barrier || !barrierHandled)
            {
                Vector3 v = velocity;
                float e = energy;
                float a = age;
                if (owner.TryInteract(hit.point, hit.normal, ref v, ref e, ref a)) { DestroySelf(); return; }
                velocity = v;
                energy = e;
                age = a;
                if (barrier) barrierHandled = true;
                transform.position = hit.point + hit.normal * 0.055f;
            }
            else transform.position = current + displacement;
        }
        else transform.position = current + displacement;

        if (age > Lifetime || transform.position.x > 7.3f || transform.position.x < -7.2f || Mathf.Abs(transform.position.y) > 5f || Mathf.Abs(transform.position.z) > 5f)
            DestroySelf();
        if (trail != null) trail.emitting = owner.TrailsEnabled;
    }

    private void DestroySelf()
    {
        if (owner != null) owner.RemoveParticle(this);
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (owner != null) owner.RemoveParticle(this);
    }
}
