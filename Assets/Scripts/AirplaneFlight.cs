using UnityEngine;

/// <summary>Moves a decorative airplane across the skyline and periodically fires at the centipede.</summary>
public class AirplaneFlight : MonoBehaviour
{
    private float direction;
    private float speed;
    private float fireInterval;
    private float fireTimer;
    private GameManager manager;

    public void Initialize(float travelDirection, float travelSpeed, float shotInterval, GameManager gameManager)
    {
        direction = travelDirection;
        speed = travelSpeed;
        fireInterval = shotInterval;
        manager = gameManager;
        fireTimer = Random.Range(0.25f, fireInterval);
    }

    private void Update()
    {
        transform.position += Vector3.right * (direction * speed * Time.deltaTime);
        fireTimer -= Time.deltaTime;
        if (fireTimer <= 0f)
        {
            FireAtCentipede();
            fireTimer = fireInterval;
        }

        if (transform.position.x < -14f || transform.position.x > 14f)
            Destroy(gameObject);
    }

    private void FireAtCentipede()
    {
        if (manager == null || manager.IsGameOver) return;
        Vector2 target = manager.GetCentipedeTarget();
        Vector2 origin = transform.position + Vector3.down * 0.18f;
        Vector2 aim = (target - origin).normalized;
        if (aim.y > -0.2f) aim = new Vector2(aim.x, -0.6f).normalized;

        GameObject projectile = new GameObject("Airplane Bullet");
        projectile.transform.position = origin;
        projectile.transform.up = aim;
        SpriteRenderer renderer = projectile.AddComponent<SpriteRenderer>();
        renderer.sprite = GameManager.SharedSquareSprite;
        renderer.color = new Color(1f, 0.34f, 0.22f);
        renderer.sortingOrder = 5;
        projectile.transform.localScale = new Vector3(0.1f, 0.24f, 1f);
        CircleCollider2D collider = projectile.AddComponent<CircleCollider2D>();
        collider.isTrigger = true;
        Rigidbody2D body = projectile.AddComponent<Rigidbody2D>();
        body.gravityScale = 0f;
        body.bodyType = RigidbodyType2D.Kinematic;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        AirplaneBullet bullet = projectile.AddComponent<AirplaneBullet>();
        bullet.Initialize(aim, manager);
    }
}

public class AirplaneBullet : MonoBehaviour
{
    private Vector2 velocity;
    private GameManager manager;

    public void Initialize(Vector2 direction, GameManager gameManager)
    {
        velocity = direction * 7f;
        manager = gameManager;
    }

    private void Update()
    {
        transform.position += (Vector3)(velocity * Time.deltaTime);
        if (transform.position.y < -5f || Mathf.Abs(transform.position.x) > 14f)
            Destroy(gameObject);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!other.name.StartsWith("Centipede Segment")) return;
        if (manager != null) manager.RemoveTailSegment();
        Destroy(gameObject);
    }
}
