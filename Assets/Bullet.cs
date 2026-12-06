using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class Bullet : MonoBehaviour 
{
    [SerializeField] private int maxBounces = 5;
    [SerializeField] private int damage = 10;

    private Rigidbody rb;
    private int bouncesLeft;

    public event System.Action onDestroyed;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        bouncesLeft = maxBounces;
    }

    private void OnDestroy()
    {
        onDestroyed?.Invoke();
    }

    private void OnCollisionEnter(Collision collision)
    {
        // Отражаемся только от объектов с компонентом Mirror
        if (collision.gameObject.TryGetComponent<Mirror>(out var mirror))
        {
            ContactPoint contact = collision.contacts[0];
            ReflectFrom(contact.point, contact.normal, mirror.Restitution);
            return;
        }

        Destroy(gameObject);
    }

    // Теперь public — его вызывает Mirror
    public void ReflectFrom(Vector3 point, Vector3 normal, float restitution)
    {
        // Закон отражения: v' = v − 2(v·n)n
        rb.linearVelocity = Vector3.Reflect(rb.linearVelocity, normal) * restitution;

        // Выталкиваем пулю из поверхности, чтобы коллизия не сработала повторно
        float push = rb.linearVelocity.magnitude * Time.fixedDeltaTime + 0.05f;
        rb.position = point + normal * push;

        bouncesLeft--;
        if (bouncesLeft <= 0) Destroy(gameObject);
    }
}
