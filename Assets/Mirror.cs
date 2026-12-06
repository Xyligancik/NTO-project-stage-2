using UnityEngine;

public class Mirror : MonoBehaviour
{
    [Header("Ќастройки отражени€")]
    [SerializeField, Range(0f, 1f)] private float restitution = 1f; // 1 Ч идеальное зеркало, меньше Ч часть энергии тер€етс€

    public float Restitution => restitution;

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.gameObject.TryGetComponent<Bullet>(out var bullet))
        {
            ContactPoint contact = collision.contacts[0];
            bullet.ReflectFrom(contact.point, contact.normal, restitution);
        }
    }
}
