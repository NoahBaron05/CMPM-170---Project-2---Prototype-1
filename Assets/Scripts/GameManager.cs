using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections;
using UnityEngine.SceneManagement;

/// <summary>
/// Tiny, self-contained first prototype: builds a city and a controllable centipede at runtime.
/// Add this component to an empty GameObject and press Play.
/// </summary>
public class GameManager : MonoBehaviour
{
    private static Sprite sharedSquareSprite;
    public static Sprite SharedSquareSprite
    {
        get
        {
            if (sharedSquareSprite == null) sharedSquareSprite = CreateSquareSprite();
            return sharedSquareSprite;
        }
    }
    [Header("Centipede")]
    [Min(2)] public int segmentCount = 5;
    [Min(0.1f)] public float headSize = 0.42f;
    [Min(0.1f)] public float segmentSize = 0.34f;
    [Min(0.1f)] public float segmentSpacing = 0.55f;
    public float climbSpeed = 5.5f;
    [Min(0.1f)] public float windowDamageRadius = 0.9f;
    private int facingDirection = 1;

    [Header("City")]
    public int buildingCount = 8;
    private int currentBuildingCount;
    [Min(0.1f)] public float buildingSpacing = 2.45f;
    [Min(0.1f)] public float buildingWidthMin = 1.25f;
    [Min(0.1f)] public float buildingWidthMax = 2.15f;
    [Min(0.1f)] public float buildingHeightMin = 1.5f;
    [Min(0.1f)] public float buildingHeightMax = 5.4f;
    [Min(0.1f)] public float windowColumnSpacing = 0.42f;
    [Min(0.1f)] public float windowRowSpacing = 0.55f;

    private readonly List<Transform> segments = new List<Transform>();
    private readonly List<LineRenderer> joints = new List<LineRenderer>();
    private readonly List<BuildingState> buildings = new List<BuildingState>();
    private readonly List<Vector3> path = new List<Vector3>();
    private bool damagingWindowsUnderCentipede;
    private int pendingTailSegments;
    private Camera gameCamera;
    private float groundY = -4f;
    private Rigidbody2D centipedeBody;
    private CircleCollider2D headCollider;
    private readonly RaycastHit2D[] movementHits = new RaycastHit2D[8];

    [Header("Movement")]
    public float movementInterval = 1.5f;
    public float moveDistancePerAction = 0.5f;
    public float climbDistancePerAction = 0.25f;

    [Header("Prototype 3 Airplanes")]
    public bool enableAirplanes;
    [Min(0.5f)] public float airplaneSpawnInterval = 5f;
    [Min(0.5f)] public float airplaneSpeed = 3f;
    [Min(0.2f)] public float airplaneFireInterval = 1.4f;

    [Header("Punching")]
    public float basePunchCooldown = 0.5f;
    private float nextPunchTime;

    [Header("Audio")]
    public AudioClip backgroundMusic;
    public AudioClip centipedeMovingSound;
    public AudioClip windowBreakingSound;
    public AudioClip buildingFallSound;
    [Range(0f, 1f)] public float musicVolume = 0.5f;
    [Range(0f, 1f)] public float effectsVolume = 0.8f;
    [Min(0.1f)] public float windowSoundDuration = 2f;
    [Min(0.1f)] public float buildingSoundDuration = 4f;

    private float movementTimer;
    private AudioSource musicSource;
    private AudioSource movementSource;
    private bool gameOver;

    public bool IsGameOver => gameOver;

    private void Start()
    {
        SetupAudio();
        BuildCamera();
        BuildCentipede();
        StartCoroutine(BuildCity());
        if (enableAirplanes) StartCoroutine(SpawnAirplanes());
    }

    private void Update()
    {
        if (gameOver)
        {
            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
            {
                if (musicSource != null) musicSource.Stop();
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            }
            return;
        }

        if (segments.Count == 0) return;

        Vector2 direction = Vector2.zero;

        if (Gamepad.current != null)
            direction = Gamepad.current.leftStick.ReadValue();

        if (Keyboard.current != null)
        {
            if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed)
                direction.x -= 1f;

            if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed)
                direction.x += 1f;

            if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed)
                direction.y -= 1f;

            if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed)
                direction.y += 1f;
        }

        if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame & Time.time >= nextPunchTime)
        {
            PunchThroughBuilding();

            float sizeMultiplier = segmentCount / (float)segments.Count;
            nextPunchTime = Time.time + basePunchCooldown * sizeMultiplier;
        }

        direction = Vector2.ClampMagnitude(direction, 1f);

        if (direction.x > 0.01f)
            facingDirection = 1;
        else if (direction.x < -0.01f)
            facingDirection = -1;

        if (movementSource != null)
        {
            if (direction.sqrMagnitude > 0f && !movementSource.isPlaying)
                movementSource.Play();
            else if (direction.sqrMagnitude == 0f && movementSource.isPlaying)
                movementSource.Stop();
        }

        movementTimer += Time.deltaTime;

        if (direction.sqrMagnitude > 0f && movementTimer >= movementInterval)
        {
            movementTimer = 0f;
            PerformMovementAction(direction);
        }
    }

    private void OnGUI()
    {
        if (!gameOver) return;

        GUIStyle style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.Max(24, Screen.height / 16),
            fontStyle = FontStyle.Bold,
            normal = { textColor = Color.white }
        };
        GUI.Label(new Rect(0f, 0f, Screen.width, Screen.height), "Press R to Restart", style);
    }

    private void SetupAudio()
    {
        musicSource = gameObject.AddComponent<AudioSource>();
        musicSource.clip = backgroundMusic;
        musicSource.loop = true;
        musicSource.volume = musicVolume;
        musicSource.spatialBlend = 0f;
        if (backgroundMusic != null) musicSource.Play();

        movementSource = gameObject.AddComponent<AudioSource>();
        movementSource.clip = centipedeMovingSound;
        movementSource.loop = true;
        movementSource.volume = effectsVolume;
        movementSource.spatialBlend = 0f;
    }

    private void PlayLimitedSound(AudioClip clip, float duration)
    {
        if (clip == null) return;
        GameObject soundObject = new GameObject("One Shot Audio");
        AudioSource source = soundObject.AddComponent<AudioSource>();
        source.clip = clip;
        source.volume = effectsVolume;
        source.spatialBlend = 0f;
        source.Play();
        Destroy(soundObject, Mathf.Min(duration, clip.length));
    }

    private void PerformMovementAction(Vector2 direction)
    {
        // Move head, resolving each axis independently
        Vector2 current = centipedeBody.position;
        Vector2 next = current;

        // Move horizontally first
        next.x = MoveAxis(
            current,
            Vector2.right,
            direction.x * moveDistancePerAction
        );

        // Temporarily update the physics body so the next collision cast
        // starts from the new horizontal position.
        centipedeBody.position = new Vector2(next.x, current.y);
        Physics2D.SyncTransforms();

        // Move vertically from the updated position
        current = centipedeBody.position;

        next.y = MoveAxis(
            current,
            Vector2.up,
            direction.y * climbDistancePerAction
        );

        // Apply movement boundaries
        GetScreenBounds(out float left, out float right, out float bottom, out float top);

        // Wrap the entire centipede around the screen.
        float wrapOffset = 0f;

        if (next.x > 9f)
        {
            wrapOffset = -18f;
        }
        else if (next.x < -9f)
        {
            wrapOffset = 18f;
        }

        if (wrapOffset != 0f)
        {
            next.x += wrapOffset;

            // Move all segments together so the centipede stays connected.
            foreach (Transform segment in segments)
            {
                segment.position += Vector3.right * wrapOffset;
            }

            // Shift the stored movement path as well.
            for (int i = 0; i < path.Count; i++)
            {
                path[i] += Vector3.right * wrapOffset;
            }
        }

        next.y = Mathf.Clamp(next.y, Mathf.Max(groundY - 0.05f, bottom + 0.5f), top - 0.5f);

        // Finalize movement
        centipedeBody.position = next;
        Physics2D.SyncTransforms();

        centipedeBody.position = next;

        // Update follower path
        path.Insert(0, segments[0].position);

        float requiredPath = segmentSpacing * (segments.Count + 1);

        while (path.Count > 2 &&
               Vector3.Distance(path[path.Count - 1], segments[0].position) > requiredPath)
        {
            path.RemoveAt(path.Count - 1);
        }

        // Update follower segments
        float distance = 0f;
        int pathIndex = 1;

        for (int i = 1; i < segments.Count; i++)
        {
            float targetDistance = segmentSpacing * i;

            while (pathIndex < path.Count && distance < targetDistance)
            {
                distance += Vector3.Distance(
                    path[pathIndex - 1],
                    path[pathIndex]
                );

                pathIndex++;
            }

            if (pathIndex < path.Count)
            {
                segments[i].position = Vector3.MoveTowards(
                    path[pathIndex - 1],
                    path[pathIndex],
                    distance - targetDistance
                );
            }
            else
            {
                segments[i].position = segments[i - 1].position;
            }
        }

        // Update connecting lines
        for (int i = 0; i < joints.Count; i++)
        {
            joints[i].SetPosition(0, segments[i].position);
            joints[i].SetPosition(1, segments[i + 1].position);
        }

        // Damage windows
        DamageWindowsUnderCentipede();
    }

    private float MoveAxis(Vector2 origin, Vector2 axis, float amount)
    {
        if (Mathf.Approximately(amount, 0f)) return axis.x != 0f ? origin.x : origin.y;
        Vector2 direction = axis * Mathf.Sign(amount);
        float distance = Mathf.Abs(amount);
        int hitCount = headCollider.Cast(direction, movementHits, distance + 0.02f);
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit2D hit = movementHits[i];
            if (hit.collider == null || hit.collider.isTrigger) continue;
            distance = Mathf.Min(distance, Mathf.Max(0f, hit.distance - 0.015f));
        }
        float start = axis.x != 0f ? origin.x : origin.y;
        return start + Mathf.Sign(amount) * distance;
    }

    private void BuildCamera()
    {
        gameCamera = Camera.main;
        if (gameCamera == null)
        {
            GameObject cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            gameCamera = cameraObject.AddComponent<Camera>();
        }
        gameCamera.orthographic = true;
        gameCamera.orthographicSize = 5f;
        gameCamera.transform.position = new Vector3(0f, 0f, -10f);
        gameCamera.backgroundColor = new Color(0.08f, 0.13f, 0.22f);
    }

    private IEnumerator BuildCity()
    {
        currentBuildingCount = buildingCount;

        MakeBlock(
            "Street",
            new Vector2(0f, groundY - 0.35f),
            new Vector2(24f, 0.7f),
            new Color(0.12f, 0.15f, 0.2f),
            -2
        );

        for (int i = 0; i < buildingCount; i++)
        {
            GetScreenBounds(out float left, out float right, out float bottom, out float top);

            // Calculate the available screen width.
            float availableWidth = right - left - 0.4f;

            // Divide the screen into building positions.
            float spacing = availableWidth / buildingCount;

            // Make sure buildings fit inside their allocated space.
            float width = Mathf.Min(
                Random.Range(buildingWidthMin, buildingWidthMax),
                spacing * 0.8f
            );

            // Position buildings evenly across the screen.
            float x = left + spacing * (i + 0.5f);

            // Make sure buildings don't extend above the screen.
            float maxHeight = top - groundY - 0.2f;

            float height = Mathf.Min(
                Random.Range(buildingHeightMin, buildingHeightMax),
                maxHeight
            );

            Vector2 buildingPosition = new Vector2(
                x,
                groundY + height * 0.5f
            );

            Vector2 buildingSize = new Vector2(width, height);

            // Wait until the player is no longer overlapping the building.
            while (
                Mathf.Abs(centipedeBody.position.x - buildingPosition.x) <
                    (buildingSize.x + headSize) * 0.5f &&
                Mathf.Abs(centipedeBody.position.y - buildingPosition.y) <
                    (buildingSize.y + headSize) * 0.5f
            )
            {
                yield return null;
            }

            // Create building.
            GameObject building = MakeBlock(
                "Building " + (i + 1),
                buildingPosition,
                buildingSize,
                new Color(
                    Random.Range(0.18f, 0.34f),
                    Random.Range(0.27f, 0.43f),
                    Random.Range(0.4f, 0.62f)
                ),
                -1
            );

            BuildingState buildingState = new BuildingState(building);
            buildings.Add(buildingState);

            // Generate windows.
            for (float wx = x - width * 0.28f;
                 wx <= x + width * 0.28f;
                 wx += windowColumnSpacing)
            {
                for (float wy = groundY + 0.38f;
                     wy < groundY + height - 0.3f;
                     wy += windowRowSpacing)
                {
                    GameObject window = MakeBlock(
                        "Window",
                        new Vector2(wx, wy),
                        new Vector2(0.16f, 0.22f),
                        new Color(0.95f, 0.72f, 0.35f),
                        0
                    );

                    buildingState.AddWindow(
                        window.GetComponent<SpriteRenderer>()
                    );
                }
            }

            yield return new WaitForSeconds(0.2f);
        }
    }

    private void DamageWindowsUnderCentipede()
    {
        List<BuildingState> buildingCopy = new List<BuildingState>(buildings);
        damagingWindowsUnderCentipede = true;
        try
        {
            foreach (Transform segment in segments)
            {
                float damageRadius = segment == segments[0] ? windowDamageRadius : windowDamageRadius * 0.88f;

                foreach (BuildingState building in buildingCopy)
                {
                    building.DamageWindowsNear(segment.position, damageRadius, this);
                }
            }
        }
        finally
        {
            damagingWindowsUnderCentipede = false;
        }

        while (pendingTailSegments > 0)
        {
            pendingTailSegments--;
            AddTailSegment();
        }
    }

    public void DamageWindow(SpriteRenderer window)
    {
        if (window == null || window.color == Color.black) return;
        PlayLimitedSound(windowBreakingSound, windowSoundDuration);
        window.color = Color.black;
        foreach (BuildingState building in buildings)
        {
            if (building.Contains(window))
            {
                if (building.AllWindowsBlack())
                {
                    PlayLimitedSound(buildingFallSound, buildingSoundDuration);
                    building.Destroy();
                    if (damagingWindowsUnderCentipede)
                        pendingTailSegments++;
                    else
                        AddTailSegment();
                    currentBuildingCount--;
                    if (currentBuildingCount == 0)
                    {
                        StartCoroutine(BuildCity());
                    }
                }
                return;
            }
        }
    }

    private void BuildCentipede()
    {
        GetScreenBounds(out float left, out float right, out float bottom, out float top);

        float tailOffset = segmentSpacing * (segmentCount - 1);
        float startX = left + tailOffset + 0.65f;

        Vector3 start = new Vector3(startX, groundY + 0.45f, 0f);

        for (int i = 0; i < segmentCount; i++)
        {
            GameObject segment = new GameObject(i == 0 ? "Centipede Head" : "Centipede Segment " + i);
            segment.transform.position = start + Vector3.left * (segmentSpacing * i);
            segment.transform.localScale = Vector3.one * (i == 0 ? headSize : segmentSize);
            SpriteRenderer renderer = segment.AddComponent<SpriteRenderer>();
            renderer.sprite = CreateCircleSprite();
            renderer.color = i == 0 ? new Color(0.9f, 0.32f, 0.25f) : new Color(0.32f, 0.82f, 0.43f);
            renderer.sortingOrder = 2;
            segments.Add(segment.transform);
            path.Add(segment.transform.position);

            if (i > 0)
            {
                CircleCollider2D segmentCollider = segment.AddComponent<CircleCollider2D>();
                segmentCollider.isTrigger = true;
            }

            if (i == 0)
            {
                // Move the head through physics so the building colliders can guide it up walls and roofs.
                centipedeBody = segment.AddComponent<Rigidbody2D>();
                centipedeBody.bodyType = RigidbodyType2D.Kinematic;
                centipedeBody.gravityScale = 0f;
                centipedeBody.useFullKinematicContacts = true;
                centipedeBody.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
                centipedeBody.interpolation = RigidbodyInterpolation2D.Interpolate;
                headCollider = segment.AddComponent<CircleCollider2D>();
                headCollider.radius = 0.48f;
            }
        }

        for (int i = 0; i < segments.Count - 1; i++)
        {
            GameObject jointObject = new GameObject("Centipede Link");
            LineRenderer line = jointObject.AddComponent<LineRenderer>();
            line.positionCount = 2;
            line.startWidth = 0.16f;
            line.endWidth = 0.16f;
            line.material = new Material(Shader.Find("Sprites/Default"));
            line.startColor = new Color(0.2f, 0.58f, 0.3f);
            line.endColor = new Color(0.2f, 0.58f, 0.3f);
            line.sortingOrder = 1;
            joints.Add(line);
        }
    }

    private IEnumerator SpawnAirplanes()
    {
        while (true)
        {
            yield return new WaitForSeconds(Random.Range(airplaneSpawnInterval * 0.65f, airplaneSpawnInterval * 1.35f));
            if (segments.Count <= 1) continue;

            bool fromLeft = Random.value > 0.5f;
            float y = Random.Range(1.5f, 4.2f);
            GameObject plane = new GameObject("Flying Airplane");
            plane.transform.position = new Vector3(fromLeft ? -13f : 13f, y, 0f);
            plane.transform.localScale = new Vector3(fromLeft ? 1f : -1f, 1f, 1f);
            SpriteRenderer body = plane.AddComponent<SpriteRenderer>();
            body.sprite = SharedSquareSprite;
            body.color = new Color(0.86f, 0.82f, 0.62f);
            body.sortingOrder = 3;
            body.transform.localScale = new Vector3(0.8f, 0.16f, 1f);
            AddPlanePart(plane.transform, "Wings", new Vector3(0f, -0.02f, 0f), new Vector3(0.22f, 0.48f, 1f), new Color(0.56f, 0.66f, 0.78f));
            AddPlanePart(plane.transform, "Tail", new Vector3(-0.32f, 0.08f, 0f), new Vector3(0.16f, 0.26f, 1f), new Color(0.56f, 0.66f, 0.78f));
            AirplaneFlight flight = plane.AddComponent<AirplaneFlight>();
            flight.Initialize(fromLeft ? 1f : -1f, airplaneSpeed, airplaneFireInterval, this);
        }
    }

    private void AddPlanePart(Transform parent, string partName, Vector3 localPosition, Vector3 size, Color color)
    {
        GameObject part = new GameObject(partName);
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPosition;
        part.transform.localScale = size;
        SpriteRenderer renderer = part.AddComponent<SpriteRenderer>();
        renderer.sprite = SharedSquareSprite;
        renderer.color = color;
        renderer.sortingOrder = 4;
    }

    private void AddTailSegment()
    {
        if (segments.Count == 0) return;

        Transform previousTail = segments[segments.Count - 1];

        Vector3 direction = Vector3.left;

        if (segments.Count > 1)
        {
            direction = (previousTail.position -
                segments[segments.Count - 2].position).normalized;

            if (direction == Vector3.zero)
                direction = Vector3.left;
        }

        Vector3 position = previousTail.position + direction * segmentSpacing;

        // Create new segment.
        GameObject segment = new GameObject("Centipede Segment " + segments.Count);
        segment.transform.position = position;
        segment.transform.localScale = Vector3.one * segmentSize;

        SpriteRenderer renderer = segment.AddComponent<SpriteRenderer>();
        renderer.sprite = CreateCircleSprite();
        renderer.color = new Color(0.32f, 0.82f, 0.43f);
        renderer.sortingOrder = 2;

        CircleCollider2D collider = segment.AddComponent<CircleCollider2D>();
        collider.isTrigger = true;

        segments.Add(segment.transform);

        // Create connection to previous tail.
        GameObject jointObject = new GameObject("Centipede Link");
        LineRenderer line = jointObject.AddComponent<LineRenderer>();

        line.positionCount = 2;
        line.startWidth = 0.16f;
        line.endWidth = 0.16f;
        line.material = new Material(Shader.Find("Sprites/Default"));
        line.startColor = new Color(0.2f, 0.58f, 0.3f);
        line.endColor = new Color(0.2f, 0.58f, 0.3f);
        line.sortingOrder = 1;

        line.SetPosition(0, previousTail.position);
        line.SetPosition(1, segment.transform.position);

        joints.Add(line);
    }

    public void RemoveTailSegment()
    {
        if (segments.Count <= 1 || gameOver) return;
        int tailIndex = segments.Count - 1;
        Destroy(segments[tailIndex].gameObject);
        segments.RemoveAt(tailIndex);
        int jointIndex = joints.Count - 1;
        if (jointIndex >= 0)
        {
            Destroy(joints[jointIndex].gameObject);
            joints.RemoveAt(jointIndex);
        }

        if (segments.Count == 1)
        {
            gameOver = true;
            if (movementSource != null) movementSource.Stop();
        }
    }

    public Vector2 GetCentipedeTarget()
    {
        if (segments.Count == 0) return Vector2.down * 3f;
        return segments[Random.Range(0, segments.Count)].position;
    }

    private static GameObject MakeBlock(string name, Vector2 position, Vector2 size, Color color, int sortingOrder)
    {
        GameObject block = new GameObject(name);
        block.transform.position = position;
        block.transform.localScale = size;
        SpriteRenderer renderer = block.AddComponent<SpriteRenderer>();
        renderer.sprite = CreateSquareSprite();
        renderer.color = color;
        renderer.sortingOrder = sortingOrder;
        if (name.StartsWith("Building") || name == "Street")
        {
            BoxCollider2D collider = block.AddComponent<BoxCollider2D>();
            collider.size = Vector2.one;
        }
        else if (name == "Window")
        {
            BoxCollider2D collider = block.AddComponent<BoxCollider2D>();
            collider.isTrigger = true;
        }
        return block;
    }

    private class BuildingState
    {
        private readonly GameObject building;
        private readonly List<SpriteRenderer> windows = new List<SpriteRenderer>();

        public BuildingState(GameObject buildingObject) { building = buildingObject; }
        public void AddWindow(SpriteRenderer window) { windows.Add(window); }
        public bool Contains(SpriteRenderer window) { return windows.Contains(window); }
        public bool IsDestroyed => building == null;
        public bool AllWindowsBlack()
        {
            foreach (SpriteRenderer window in windows)
                if (window != null && window.color != Color.black) return false;
            return true;
        }
        public void DamageWindowsNear(Vector2 position, float radius, GameManager manager)
        {
            foreach (SpriteRenderer window in windows)
            {
                if (window == null || window.color == Color.black) continue;
                if (Vector2.Distance(position, window.transform.position) <= radius)
                    manager.DamageWindow(window);
            }
        }
        public void Destroy()
        {
            foreach (SpriteRenderer window in windows)
                if (window != null) UnityEngine.Object.Destroy(window.gameObject);
            if (building != null) UnityEngine.Object.Destroy(building);
        }

        public Bounds GetBounds()
        {
            return building.GetComponent<BoxCollider2D>().bounds;
        }

    }

    private static Sprite CreateSquareSprite()
    {
        Texture2D texture = new Texture2D(1, 1);
        texture.SetPixel(0, 0, Color.white);
        texture.Apply();
        // One pixel should represent one world unit so transform scale matches the requested block size.
        return Sprite.Create(texture, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
    }

    private static Sprite CreateCircleSprite()
    {
        const int size = 32;
        Texture2D texture = new Texture2D(size, size);
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x + 0.5f - size * 0.5f) / (size * 0.5f);
            float dy = (y + 0.5f - size * 0.5f) / (size * 0.5f);
            texture.SetPixel(x, y, dx * dx + dy * dy <= 1f ? Color.white : Color.clear);
        }
        texture.filterMode = FilterMode.Bilinear;
        texture.Apply();
        // A 32-pixel circle at 32 PPU has a one-unit diameter before its transform scale is applied.
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
    }

    private void GetScreenBounds(out float left, out float right, out float bottom, out float top)
    {
        float halfHeight = gameCamera.orthographicSize;
        float halfWidth = halfHeight * gameCamera.aspect;

        Vector3 cameraPosition = gameCamera.transform.position;

        left = cameraPosition.x - halfWidth;
        right = cameraPosition.x + halfWidth;
        bottom = cameraPosition.y - halfHeight;
        top = cameraPosition.y + halfHeight;
    }

    private void PunchThroughBuilding()
    {
        if (segments.Count == 0) return;

        // Only punch if the head is touching a building.
        Collider2D[] hits = Physics2D.OverlapCircleAll(
            centipedeBody.position,
            headSize * 0.5f
        );

        bool touchingBuilding = false;

        foreach (Collider2D hit in hits)
        {
            if (hit.gameObject.name.StartsWith("Building"))
            {
                touchingBuilding = true;
                break;
            }
        }

        if (!touchingBuilding) return;

        Vector2 currentPosition = centipedeBody.position;

        BuildingState targetBuilding = null;
        Bounds targetBounds = new Bounds();
        float closestDistance = float.MaxValue;

        foreach (BuildingState building in buildings)
        {
            if (building == null || building.IsDestroyed)
                continue;

            Bounds bounds = building.GetBounds();

            // Only target buildings at the centipede's height.
            if (currentPosition.y + headSize * 0.5f < bounds.min.y ||
                currentPosition.y - headSize * 0.5f > bounds.max.y)
                continue;

            // Find the closest building in the facing direction.
            if (facingDirection == 1 && bounds.max.x > currentPosition.x)
            {
                float distance = Mathf.Max(0f, bounds.min.x - currentPosition.x);

                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    targetBuilding = building;
                    targetBounds = bounds;
                }
            }
            else if (facingDirection == -1 && bounds.min.x < currentPosition.x)
            {
                float distance = Mathf.Max(0f, currentPosition.x - bounds.max.x);

                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    targetBuilding = building;
                    targetBounds = bounds;
                }
            }
        }

        if (targetBuilding == null) return;

        // Determine where the centipede should end up.
        float destinationX = facingDirection == 1
            ? targetBounds.max.x + headSize * 0.5f
            : targetBounds.min.x - headSize * 0.5f;

        float movementAmount = destinationX - currentPosition.x;
        Vector3 offset = Vector3.right * movementAmount;

        // Move the entire centipede through the building.
        foreach (Transform segment in segments)
        {
            segment.position += offset;
        }

        // Move the physics body.
        centipedeBody.position = new Vector2(destinationX, currentPosition.y);
        Physics2D.SyncTransforms();

        // Update the stored movement path.
        for (int i = 0; i < path.Count; i++)
        {
            path[i] += offset;
        }

        // Damage windows near the point where the centipede hit.
        Vector2 impactPosition = new Vector2(
            facingDirection == 1 ? targetBounds.min.x : targetBounds.max.x,
            currentPosition.y
        );

        targetBuilding.DamageWindowsNear(
            impactPosition,
            windowDamageRadius,
            this
        );

        // Update the connecting lines.
        for (int i = 0; i < joints.Count; i++)
        {
            joints[i].SetPosition(0, segments[i].position);
            joints[i].SetPosition(1, segments[i + 1].position);
        }
    }
}
