using UnityEngine;

public class Shooter : MonoBehaviour
{
    [Header("Настройки стрельбы")]
    [SerializeField] private GameObject bulletPrefab; // префаб снаряда
    [SerializeField] private Transform firePoint;     // точка вылета (пустой дочерний объект)
    [SerializeField] private float fireRate = 2f;     // выстрелов в секунду
    [SerializeField] private float bulletSpeed = 20f; // скорость снаряда
    [SerializeField] private float bulletLifetime = 5f; // время жизни снаряда

    private float nextFireTime;

    private void Update()
    {
        if (Time.time >= nextFireTime)
        {
            Shoot();
            nextFireTime = Time.time + 1f / fireRate;
        }
    }

    private void Shoot()
    {
        GameObject bullet = Instantiate(bulletPrefab, firePoint.position, firePoint.rotation);
        Rigidbody rb = bullet.GetComponent<Rigidbody>();

        // Направление берём от firePoint — куда смотрит точка вылета, туда и летит
        rb.linearVelocity = firePoint.forward * bulletSpeed;

        Destroy(bullet, bulletLifetime);
    }
}
