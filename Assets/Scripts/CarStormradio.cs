using UnityEngine;
using System.Collections.Generic;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class CarStormRadio : MonoBehaviour
{
    enum State
    {
        Menu, Instructions, Settings, Driving,
        Radio, Pause, Checkpoint, GameOver, Victory
    }

    enum ObstacleType
    {
        Log, AbandonedCar, Cone
    }

    class Obstacle
    {
        public float x;
        public float position;
        public ObstacleType type;
        public bool damaged;
    }

    [Header("Driving Settings")]
    public float acceleration = 3f;
    public float braking = 5f;
    public float steering = 4.5f;
    public float maximumSpeed = 7f;
    public float roadLimit = 2.45f;

    [Header("Optional Artwork")]
    public Sprite carArtwork;

    [Header("Audio Settings")]
    public AudioClip rainClip;

    [Range(0f, 1f)]
    public float rainVolume = 0.45f;

    [Header("Collision Testing")]
    public bool showHitboxes = false;

    const float destination = 9000f;
    const float sectionLength = 3000f;
    const float radioInterval = 1000f;
    const float pixelsPerMeter = 5.5f;

    State state = State.Menu;
    State previousState;

    float distance;
    float speed;
    float health = 100f;
    float carX = 480f;

    float damageTimer;
    float lightningTimer = 8f;
    float lightningFlash;

    float engineVolume = 0.3f;
    float effectsVolume = 0.5f;

    int section;
    int nextRadio = 1;
    int radioIndex;

    bool showRain = true;
    bool enableThunder = true;

    AudioSource rainSource;
    AudioSource engineSource;
    AudioSource effectsSource;

    AudioClip thunderSound;
    AudioClip radioSound;
    AudioClip crashSound;

    GUIStyle titleStyle;
    GUIStyle headingStyle;
    GUIStyle textStyle;
    GUIStyle smallStyle;
    GUIStyle buttonStyle;

    List<Obstacle> obstacles = new List<Obstacle>();

    Vector2[] rainDrops = new Vector2[180];

    Color dark = new Color32(12, 22, 32, 255);
    Color accent = new Color32(104, 214, 193, 255);
    Color white = new Color32(235, 242, 247, 255);

    string[] levelNames =
    {
        "THE WARNING",
        "THE BLOCKED HIGHWAY",
        "THE FINAL STRETCH"
    };

    string[] radioMessages =
    {
        "DISPATCH: Fallen logs are blocking the left lane. Stay right.",

        "HIGHWAY PATROL: An abandoned vehicle is blocking the center lane. Move left.",

        "EMERGENCY SERVICES: Construction cones are blocking the right lane. Stay left.",

        "UNKNOWN DRIVER: The right lane is clear. Trust me and keep right.",

        "DISPATCH: Fallen trees ahead. The center lane is your safest option.",

        "EMERGENCY BROADCAST: Abandoned vehicles ahead. Stay left.",

        "UNKNOWN SIGNAL: Take the center lane. The road ahead is dangerous.",

        "RESCUE TEAM: Shelter is one kilometer ahead. Keep right and stay alert."
    };

    string[,] radioChoices =
    {
        { "FOLLOW WARNING", "STAY LEFT" },
        { "MOVE LEFT", "STAY CENTER" },
        { "STAY LEFT", "TAKE RIGHT LANE" },
        { "TRUST DRIVER", "STAY LEFT" },
        { "STAY CENTER", "TAKE RIGHT LANE" },
        { "STAY LEFT", "TAKE CENTER LANE" },
        { "TRUST SIGNAL", "TAKE RIGHT LANE" },
        { "KEEP RIGHT", "STAY CENTER" }
    };

    int[,] choiceLanes =
    {
        { 2, 0 },
        { 0, 1 },
        { 0, 2 },
        { 2, 0 },
        { 1, 2 },
        { 0, 1 },
        { 1, 2 },
        { 2, 1 }
    };

    int[] blockedLanes =
    {
        0, 1, 2, 2, 2, 1, 1, 1
    };

    ObstacleType[] radioObstacleTypes =
    {
        ObstacleType.Log,
        ObstacleType.AbandonedCar,
        ObstacleType.Cone,
        ObstacleType.AbandonedCar,
        ObstacleType.Log,
        ObstacleType.AbandonedCar,
        ObstacleType.Log,
        ObstacleType.Cone
    };

    // INITIAL SETUP

    void Awake()
    {
        Application.targetFrameRate = 60;

        if (FindFirstObjectByType<AudioListener>() == null)
            gameObject.AddComponent<AudioListener>();

        for (int i = 0; i < rainDrops.Length; i++)
        {
            rainDrops[i] = new Vector2(
                Random.Range(0f, 960f),
                Random.Range(0f, 600f));
        }

        rainSource = CreateAudio(true);
        engineSource = CreateAudio(true);
        effectsSource = CreateAudio(false);

        rainSource.clip = rainClip != null
            ? rainClip
            : GenerateSound("Rain", 8f);

        engineSource.clip = GenerateSound("Engine", 2f);

        thunderSound = GenerateSound("Thunder", 3f);
        radioSound = GenerateSound("Radio", 0.7f);
        crashSound = GenerateSound("Crash", 0.4f);

        state = State.Menu;
    }

    AudioSource CreateAudio(bool loop)
    {
        AudioSource source =
            gameObject.AddComponent<AudioSource>();

        source.loop = loop;
        source.playOnAwake = false;
        source.spatialBlend = 0f;

        return source;
    }

    // MAIN GAME LOOP

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);

        if (Pressed("escape"))
        {
            if (state == State.Driving ||
                state == State.Radio)
            {
                PauseGame();
            }
            else if (state == State.Pause)
            {
                state = previousState;
            }
        }

        if (state == State.Menu ||
            state == State.Driving ||
            state == State.Radio)
        {
            AnimateRain(dt);
        }

        if (state == State.Radio)
        {
            if (Pressed("1"))
                ChooseRadio(0);
            else if (Pressed("2"))
                ChooseRadio(1);

            return;
        }

        if (state != State.Driving)
            return;

        if (Pressed("r"))
        {
            StartSection(section);
            return;
        }

        damageTimer = Mathf.Max(
            0f, damageTimer - dt);

        float previousX = carX;
        float previousDistance = distance;

        Drive(dt);

        float targetDistance = Mathf.Min(
            distance + speed * 10f * dt,
            (section + 1) * sectionLength);

        if (nextRadio <= 8)
        {
            targetDistance = Mathf.Min(
                targetDistance,
                nextRadio * radioInterval);
        }

        distance = targetDistance;

        CheckCollisions(previousX, previousDistance);

        UpdateStorm(dt);

        if (health <= 0)
        {
            speed = 0;
            state = State.GameOver;
            return;
        }

        // LEVEL COMPLETION

        if (distance >= (section + 1) * sectionLength)
        {
            distance = (section + 1) * sectionLength;

            speed = 0;

            if (section == 2)
            {
                carX = 480f;
                lightningFlash = 0f;
                damageTimer = 0f;

                state = State.Victory;
            }
            else
            {
                state = State.Checkpoint;
            }

            return;
        }

        // RADIO EVERY 1000 METERS

        if (nextRadio <= 8 &&
            distance >= nextRadio * radioInterval)
        {
            distance = nextRadio * radioInterval;
            OpenRadio();
        }
    }

    // DRIVING CONTROLS

    void Drive(float dt)
    {
        bool forward = Held("w") || Held("up");
        bool brake = Held("s") || Held("down");

        if (brake)
        {
            speed = Mathf.MoveTowards(
                speed, 0, braking * dt);
        }
        else if (forward)
        {
            speed = Mathf.MoveTowards(
                speed, maximumSpeed,
                acceleration * dt);
        }
        else
        {
            speed = Mathf.MoveTowards(
                speed, 0, 0.7f * dt);
        }

        if (speed <= 0.01f)
            return;

        float direction = 0;

        if (Held("a") || Held("left"))
            direction -= 1;

        if (Held("d") || Held("right"))
            direction += 1;

        carX += direction * steering * 65f * dt;

        float limit = Mathf.Clamp(
            roadLimit * 75f, 0f, 175f);

        carX = Mathf.Clamp(
            carX, 480f - limit, 480f + limit);

        // Slow down when approaching the shelter.

        if (section == 2 && distance >= 8950f)
        {
            speed = Mathf.Min(speed, 3f);
        }

        // Guide the vehicle into the shelter driveway.

        if (section == 2 && distance >= 8980f)
        {
            carX = Mathf.MoveTowards(
                carX, 480f, 300f * dt);
        }
    }

    // LEVEL MANAGEMENT

    void StartSection(int number)
    {
        section = Mathf.Clamp(number, 0, 2);

        distance = section * sectionLength;

        health = 100f;
        speed = 0f;
        carX = 480f;

        damageTimer = 0f;
        lightningFlash = 0f;

        lightningTimer = Random.Range(5f, 12f);

        obstacles.Clear();
        effectsSource.Stop();

        GenerateLevelObstacles();

        state = State.Driving;

        nextRadio = section == 0
            ? 1
            : section * 3;

        if (section > 0)
            OpenRadio();
    }

    void OpenMenu()
    {
        obstacles.Clear();
        effectsSource.Stop();

        distance = 0;
        speed = 0;
        section = 0;
        health = 100;
        carX = 480;
        nextRadio = 1;

        damageTimer = 0;
        lightningFlash = 0;

        state = State.Menu;
    }

    void PauseGame()
    {
        previousState = state;
        state = State.Pause;
    }

    void OnApplicationFocus(bool focused)
    {
        if (!focused &&
            (state == State.Driving ||
             state == State.Radio))
        {
            PauseGame();
        }
    }

    // STATIONARY OBSTACLES

    float LanePosition(int lane)
    {
        return 340f + lane * 140f;
    }

    void AddObstacle(
        int lane,
        float position,
        ObstacleType type)
    {
        obstacles.Add(new Obstacle
        {
            x = LanePosition(lane),
            position = position,
            type = type,
            damaged = false
        });
    }

    void AddConeGroup(int lane, float position)
    {
        float center = LanePosition(lane);

        for (int i = -1; i <= 1; i++)
        {
            obstacles.Add(new Obstacle
            {
                x = center + i * 32f,
                position = position,
                type = ObstacleType.Cone,
                damaged = false
            });
        }
    }

    void AddRandomObstacle(int lane, float position)
    {
        ObstacleType type =
            (ObstacleType)Random.Range(0, 3);

        if (type == ObstacleType.Cone)
        {
            AddConeGroup(lane, position);
        }
        else
        {
            AddObstacle(lane, position, type);
        }
    }

    // LEVEL DIFFICULTY

    void GenerateLevelObstacles()
    {
        float start = section * sectionLength;
        float end = start + sectionLength;

        // Clear the final approach to the shelter.

        if (section == 2)
        {
            end -= 150f;
        }

        float spacing;

        if (section == 0)
            spacing = 65f;
        else if (section == 1)
            spacing = 45f;
        else
            spacing = 40f;

        int safeLane = 1;

        for (float position = start + 100f;
             position < end - 40f;
             position += spacing)
        {
            float remainder = position % 1000f;

            if (remainder < 100f ||
                remainder > 950f)
            {
                continue;
            }

            int minimumLane =
                Mathf.Max(0, safeLane - 1);

            int maximumLane =
                Mathf.Min(2, safeLane + 1);

            safeLane = Random.Range(
                minimumLane, maximumLane + 1);

            int firstLane = (safeLane + 1) % 3;
            int secondLane = (safeLane + 2) % 3;

            AddRandomObstacle(firstLane, position);

            // LEVEL 1

            if (section == 0 &&
                Random.value < 0.65f)
            {
                AddRandomObstacle(
                    secondLane, position);
            }

            // LEVEL 2

            if (section == 1)
            {
                AddRandomObstacle(
                    secondLane, position);
            }

            // LEVEL 3 - REDUCED DIFFICULTY

            if (section == 2)
            {
                if (Random.value < 0.85f)
                {
                    AddRandomObstacle(
                        secondLane, position);
                }

                if (Random.value < 0.25f)
                {
                    AddObstacle(
                        firstLane,
                        position + 8f,
                        ObstacleType.Cone);
                }
            }
        }
    }

    // FIXED WORLD POSITIONS

    float ObstacleScreenY(
        Obstacle obstacle,
        float playerDistance)
    {
        return 470f -
            (obstacle.position - playerDistance)
            * pixelsPerMeter;
    }

    // COLLISION BOUNDARIES

    Vector2 ObstacleHalfSize(Obstacle obstacle)
    {
        switch (obstacle.type)
        {
            case ObstacleType.Log:
                return new Vector2(44f, 8f);

            case ObstacleType.AbandonedCar:
                return new Vector2(23f, 43f);

            case ObstacleType.Cone:
                return new Vector2(10f, 10f);
        }

        return Vector2.zero;
    }

    bool RectangleOverlap(
        float ax, float ay,
        float aw, float ah,
        float bx, float by,
        float bw, float bh)
    {
        return Mathf.Abs(ax - bx) < aw + bw &&
               Mathf.Abs(ay - by) < ah + bh;
    }

    bool HitsObstacle(
        Obstacle obstacle,
        float playerX,
        float playerDistance)
    {
        float y = ObstacleScreenY(
            obstacle, playerDistance);

        Vector2 half = ObstacleHalfSize(obstacle);

        return RectangleOverlap(
            playerX, 470f,
            23f, 45f,
            obstacle.x, y,
            half.x, half.y);
    }

    void CheckCollisions(
        float previousX,
        float previousDistance)
    {
        float horizontalMovement =
            Mathf.Abs(carX - previousX);

        float verticalMovement =
            Mathf.Abs(distance - previousDistance)
            * pixelsPerMeter;

        float travel = Mathf.Max(
            horizontalMovement,
            verticalMovement);

        int steps = Mathf.Max(
            1, Mathf.CeilToInt(travel / 3f));

        foreach (Obstacle obstacle in obstacles)
        {
            if (obstacle.damaged)
                continue;

            if (obstacle.position < previousDistance - 25f ||
                obstacle.position > distance + 25f)
            {
                continue;
            }

            bool hit = false;

            for (int step = 0; step <= steps; step++)
            {
                float t = (float)step / steps;

                float testX = Mathf.Lerp(
                    previousX, carX, t);

                float testDistance = Mathf.Lerp(
                    previousDistance, distance, t);

                if (HitsObstacle(
                    obstacle,
                    testX,
                    testDistance))
                {
                    hit = true;
                    break;
                }
            }

            if (!hit)
                continue;

            obstacle.damaged = true;

            if (damageTimer > 0f)
                continue;

            health = Mathf.Max(0f, health - 20f);

            damageTimer = 0.65f;
            speed *= 0.65f;

            PlayEffect(crashSound);

            if (health <= 0)
                break;
        }
    }

    // RADIO SYSTEM

    void OpenRadio()
    {
        radioIndex = Mathf.Clamp(
            nextRadio - 1, 0, 7);

        nextRadio++;
        speed = 0;

        state = State.Radio;

        PlayEffect(radioSound);
    }

    void ChooseRadio(int choice)
    {
        obstacles.RemoveAll(o =>
            o.position >= distance - 25f &&
            o.position <= distance + 100f);

        carX = LanePosition(
            choiceLanes[radioIndex, choice]);

        int blockedLane = blockedLanes[radioIndex];

        ObstacleType type =
            radioObstacleTypes[radioIndex];

        if (type == ObstacleType.Cone)
        {
            AddConeGroup(
                blockedLane,
                distance + 65f);
        }
        else
        {
            AddObstacle(
                blockedLane,
                distance + 65f,
                type);
        }

        if (section > 0)
        {
            // Keep the recommended safe lane open.

            int safeLane =
                choiceLanes[radioIndex,
                    radioIndex == 3 ||
                    radioIndex == 6 ? 1 : 0];

            int additionalLane =
                3 - blockedLane - safeLane;

            AddRandomObstacle(
                additionalLane,
                distance + 85f);
        }

        state = State.Driving;
    }

    // WEATHER SYSTEM

    void AnimateRain(float dt)
    {
        if (!showRain)
            return;

        float intensity = 1f + section * 0.25f;

        for (int i = 0; i < rainDrops.Length; i++)
        {
            rainDrops[i].x -= 100f * dt;

            rainDrops[i].y +=
                650f * intensity * dt;

            if (rainDrops[i].y > 600f ||
                rainDrops[i].x < 0f)
            {
                rainDrops[i] = new Vector2(
                    Random.Range(0f, 1060f),
                    Random.Range(-100f, 0f));
            }
        }
    }

    void UpdateStorm(float dt)
    {
        lightningFlash = Mathf.Max(
            0f, lightningFlash - dt * 2f);

        if (!enableThunder)
            return;

        // No thunder during the final shelter approach.

        if (section == 2 && distance >= 8950f)
            return;

        lightningTimer -= dt;

        if (lightningTimer <= 0)
        {
            lightningFlash = 0.35f;

            PlayEffect(thunderSound);

            lightningTimer =
                Random.Range(7f, 15f);
        }
    }

    // AUDIO SYSTEM

    void LateUpdate()
    {
        bool driving = state == State.Driving;
        bool radio = state == State.Radio;

        rainSource.volume =
            radio ? rainVolume * 0.35f : rainVolume;

        if (section == 2 && distance >= 8900f)
        {
            rainSource.volume *= Mathf.Lerp(
                1f, 0.2f,
                Mathf.InverseLerp(
                    8900f, 9000f, distance));
        }

        float ratio = Mathf.Clamp01(
            speed / Mathf.Max(0.1f, maximumSpeed));

        engineSource.volume =
            engineVolume * Mathf.Lerp(0.25f, 1f, ratio);

        engineSource.pitch =
            Mathf.Lerp(0.7f, 1.6f, ratio);

        effectsSource.volume = effectsVolume;

        SetLoop(rainSource, driving || radio);
        SetLoop(engineSource, driving);

        if (state == State.Pause)
        {
            effectsSource.Pause();
        }
        else if (driving || radio ||
                 state == State.GameOver)
        {
            effectsSource.UnPause();
        }
        else
        {
            effectsSource.Stop();
        }
    }

    void SetLoop(AudioSource source, bool active)
    {
        if (active && !source.isPlaying)
            source.Play();

        if (!active && source.isPlaying)
            source.Stop();
    }

    void PlayEffect(AudioClip clip)
    {
        if (clip != null)
        {
            effectsSource.volume = effectsVolume;
            effectsSource.PlayOneShot(clip);
        }
    }

    // GENERATED SOUND EFFECTS

    AudioClip GenerateSound(
        string type, float duration)
    {
        int rate = 22050;

        int count =
            Mathf.CeilToInt(rate * duration);

        float[] samples = new float[count];

        float filtered = 0;
        float previous = 0;

        for (int i = 0; i < count; i++)
        {
            float t = (float)i / rate;

            float noise =
                Random.Range(-1f, 1f);

            float envelope =
                1f - (float)i / count;

            if (type == "Rain")
            {
                filtered =
                    filtered * 0.85f + noise * 0.15f;

                float high = noise - previous;

                previous = noise;

                samples[i] =
                    filtered * 0.8f + high * 0.15f;
            }
            else if (type == "Engine")
            {
                samples[i] =
                    Mathf.Sin(t * 2f * Mathf.PI * 45f)
                    * 0.18f +
                    Mathf.Sin(t * 2f * Mathf.PI * 90f)
                    * 0.08f +
                    Mathf.Sin(t * 2f * Mathf.PI * 135f)
                    * 0.04f;
            }
            else if (type == "Thunder")
            {
                filtered =
                    filtered * 0.96f + noise * 0.04f;

                samples[i] =
                    (filtered * 1.8f +
                    Mathf.Sin(t * 2f * Mathf.PI * 38f)
                    * 0.1f)
                    * envelope * envelope;
            }
            else if (type == "Radio")
            {
                samples[i] =
                    (noise * 0.22f +
                    Mathf.Sin(t * 2f * Mathf.PI * 700f)
                    * 0.12f) * envelope;
            }
            else
            {
                samples[i] =
                    (noise * 0.45f +
                    Mathf.Sin(t * 2f * Mathf.PI * 85f)
                    * 0.2f) * envelope;
            }

            samples[i] = Mathf.Clamp(
                samples[i], -1f, 1f);
        }

        if (type != "Engine")
        {
            int fade = Mathf.Min(
                rate / 100, count / 2);

            for (int i = 0; i < fade; i++)
            {
                float amount = (float)i / fade;

                samples[i] *= amount;

                samples[count - 1 - i] *= amount;
            }
        }

        AudioClip clip = AudioClip.Create(
            type, count, 1, rate, false);

        clip.SetData(samples, 0);

        return clip;
    }

    // KEYBOARD INPUT

    bool Held(string key)
    {
#if ENABLE_INPUT_SYSTEM

        Keyboard k = Keyboard.current;

        if (k == null)
            return false;

        switch (key)
        {
            case "w": return k.wKey.isPressed;
            case "s": return k.sKey.isPressed;
            case "a": return k.aKey.isPressed;
            case "d": return k.dKey.isPressed;

            case "up":
                return k.upArrowKey.isPressed;

            case "down":
                return k.downArrowKey.isPressed;

            case "left":
                return k.leftArrowKey.isPressed;

            case "right":
                return k.rightArrowKey.isPressed;
        }

#else

        switch (key)
        {
            case "w": return Input.GetKey(KeyCode.W);
            case "s": return Input.GetKey(KeyCode.S);
            case "a": return Input.GetKey(KeyCode.A);
            case "d": return Input.GetKey(KeyCode.D);

            case "up":
                return Input.GetKey(KeyCode.UpArrow);

            case "down":
                return Input.GetKey(KeyCode.DownArrow);

            case "left":
                return Input.GetKey(KeyCode.LeftArrow);

            case "right":
                return Input.GetKey(KeyCode.RightArrow);
        }

#endif

        return false;
    }

    bool Pressed(string key)
    {
#if ENABLE_INPUT_SYSTEM

        Keyboard k = Keyboard.current;

        if (k == null)
            return false;

        switch (key)
        {
            case "escape":
                return k.escapeKey.wasPressedThisFrame;

            case "r":
                return k.rKey.wasPressedThisFrame;

            case "1":
                return k.digit1Key.wasPressedThisFrame;

            case "2":
                return k.digit2Key.wasPressedThisFrame;
        }

#else

        switch (key)
        {
            case "escape":
                return Input.GetKeyDown(KeyCode.Escape);

            case "r":
                return Input.GetKeyDown(KeyCode.R);

            case "1":
                return Input.GetKeyDown(KeyCode.Alpha1);

            case "2":
                return Input.GetKeyDown(KeyCode.Alpha2);
        }

#endif

        return false;
    }

    // USER INTERFACE STYLES

    GUIStyle MakeStyle(
        int size, Color color, bool bold)
    {
        GUIStyle style =
            new GUIStyle(GUI.skin.label);

        style.fontSize = size;
        style.wordWrap = true;
        style.normal.textColor = color;

        style.fontStyle = bold
            ? FontStyle.Bold : FontStyle.Normal;

        return style;
    }

    void SetupStyles()
    {
        if (titleStyle != null)
            return;

        titleStyle = MakeStyle(58, white, true);
        headingStyle = MakeStyle(30, white, true);
        textStyle = MakeStyle(18, white, false);
        smallStyle = MakeStyle(13, accent, true);

        buttonStyle =
            new GUIStyle(GUI.skin.button);

        buttonStyle.fontSize = 16;
        buttonStyle.fontStyle = FontStyle.Bold;
    }

    void Fill(
        float x, float y,
        float w, float h,
        Color color)
    {
        Color old = GUI.color;

        GUI.color = color;

        GUI.DrawTexture(
            new Rect(x, y, w, h),
            Texture2D.whiteTexture);

        GUI.color = old;
    }

    void Text(
        float x, float y,
        float w, float h,
        string value, GUIStyle style)
    {
        GUI.Label(
            new Rect(x, y, w, h),
            value, style);
    }

    bool Button(
        float x, float y,
        float w, string value)
    {
        Color old = GUI.backgroundColor;

        GUI.backgroundColor =
            new Color32(65, 130, 135, 255);

        bool clicked = GUI.Button(
            new Rect(x, y, w, 44),
            value, buttonStyle);

        GUI.backgroundColor = old;

        return clicked;
    }

    void DrawSprite(Sprite sprite, Rect rect)
    {
        Texture2D texture = sprite.texture;
        Rect r = sprite.rect;

        Rect uv = new Rect(
            r.x / texture.width,
            r.y / texture.height,
            r.width / texture.width,
            r.height / texture.height);

        GUI.DrawTextureWithTexCoords(
            rect, texture, uv);
    }

    // HIGHWAY GRAPHICS

    void DrawRoad()
    {
        float offset =
            (distance * pixelsPerMeter) % 100f;

        Fill(0, 0, 960, 600,
            new Color32(12, 29, 29, 255));

        // Roadside scenery

        for (int i = 0; i < 8; i++)
        {
            float y = i * 100 + offset - 100;

            Fill(100, y, 12, 55,
                new Color32(53, 65, 59, 255));

            Fill(850, y, 12, 55,
                new Color32(53, 65, 59, 255));

            Fill(75, y, 60, 35,
                new Color32(22, 49, 40, 255));

            Fill(825, y, 60, 35,
                new Color32(22, 49, 40, 255));

            Fill(190, y + 20, 8, 30,
                new Color32(90, 100, 100, 255));

            Fill(760, y + 20, 8, 30,
                new Color32(90, 100, 100, 255));
        }

        // Road shoulders

        Fill(245, 0, 470, 600,
            new Color32(72, 80, 83, 255));

        // Asphalt

        Fill(265, 0, 430, 600,
            new Color32(38, 46, 55, 255));

        // Road edges

        Fill(270, 0, 5, 600,
            new Color32(220, 205, 135, 255));

        Fill(685, 0, 5, 600,
            new Color32(220, 205, 135, 255));

        // Lane markings

        for (int i = -1; i < 7; i++)
        {
            float y = i * 100 + offset;

            Fill(407, y, 5, 48,
                new Color32(160, 170, 175, 255));

            Fill(547, y, 5, 48,
                new Color32(160, 170, 175, 255));
        }

        // Wet road reflections

        Fill(280, 0, 18, 600,
            new Color(0.4f, 0.6f, 0.7f, 0.07f));

        Fill(665, 0, 12, 600,
            new Color(0.4f, 0.6f, 0.7f, 0.07f));
    }

    // EMERGENCY SHELTER

    void DrawShelter()
    {
        if (section != 2 || distance < 8900f)
            return;

        float y = 470f -
            (destination - distance) * pixelsPerMeter;

        // Shelter grounds

        Fill(220, y - 240, 520, 320,
            new Color32(70, 85, 77, 255));

        // Driveway

        Fill(380, y - 60, 200, 200,
            new Color32(105, 115, 115, 255));

        // Building shadow

        Fill(290, y - 205, 410, 160,
            new Color(0, 0, 0, 0.5f));

        // Concrete building

        Fill(280, y - 210, 400, 150,
            new Color32(145, 155, 150, 255));

        // Green roof

        Fill(270, y - 220, 420, 90,
            new Color32(52, 92, 75, 255));

        // Roof details

        for (int i = 0; i < 5; i++)
        {
            Fill(
                280,
                y - 210 + i * 15,
                400, 2,
                new Color32(35, 70, 55, 255));
        }

        // Shelter sign

        Fill(330, y - 195, 300, 35,
            new Color32(20, 55, 40, 255));

        Text(345, y - 190, 280, 30,
            "EMERGENCY SHELTER", textStyle);

        // Left illuminated window

        Fill(305, y - 120, 85, 45,
            new Color32(245, 220, 150, 255));

        Fill(345, y - 120, 4, 45,
            new Color32(65, 75, 70, 255));

        Fill(305, y - 100, 85, 4,
            new Color32(65, 75, 70, 255));

        // Right illuminated window

        Fill(570, y - 120, 85, 45,
            new Color32(245, 220, 150, 255));

        Fill(610, y - 120, 4, 45,
            new Color32(65, 75, 70, 255));

        Fill(570, y - 100, 85, 4,
            new Color32(65, 75, 70, 255));

        // Entrance

        Fill(420, y - 130, 120, 70,
            new Color32(25, 45, 40, 255));

        Fill(430, y - 120, 100, 60,
            new Color32(65, 90, 80, 255));

        Fill(478, y - 120, 4, 60,
            new Color32(20, 40, 30, 255));

        // Door handles

        Fill(468, y - 90, 5, 12,
            Color.white);

        Fill(487, y - 90, 5, 12,
            Color.white);

        // Entrance light glow

        Fill(380, y - 145, 50, 50,
            new Color(1f, 0.85f, 0.4f, 0.15f));

        Fill(530, y - 145, 50, 50,
            new Color(1f, 0.85f, 0.4f, 0.15f));

        // Entrance lights

        Fill(400, y - 125, 12, 12,
            new Color32(255, 240, 170, 255));

        Fill(548, y - 125, 12, 12,
            new Color32(255, 240, 170, 255));

        // Entrance steps

        Fill(410, y - 60, 140, 8,
            new Color32(180, 185, 180, 255));

        Fill(400, y - 52, 160, 8,
            new Color32(155, 165, 160, 255));

        // Safe parking area

        Fill(410, y - 55, 140, 115,
            new Color(0.2f, 0.8f, 0.4f, 0.2f));

        DrawOutline(
            410, y - 55, 140, 115,
            Color.green);

        Text(435, y + 62, 120, 25,
            "SAFE ZONE", smallStyle);

        // Parking markings

        Fill(420, y - 35, 3, 75,
            new Color32(225, 230, 220, 255));

        Fill(537, y - 35, 3, 75,
            new Color32(225, 230, 220, 255));

        // Shelter entrance arrows

        if (distance < destination)
        {
            Text(465, y + 90, 40, 40,
                "^", headingStyle);
        }
    }

    // PLAYER VEHICLE

    void DrawCar()
    {
        float x = carX;

        // Headlights

        for (int i = 0; i < 8; i++)
        {
            float width = 55 + i * 10;

            Fill(
                x - width / 2,
                420 - i * 18,
                width, 18,
                new Color(
                    1f, 0.95f, 0.65f,
                    0.09f - i * 0.009f));
        }

        if (carArtwork != null)
        {
            Color old = GUI.color;

            if (damageTimer > 0)
                GUI.color = new Color(1, 0.5f, 0.5f);

            DrawSprite(
                carArtwork,
                new Rect(x - 32, 420, 64, 100));

            GUI.color = old;

            return;
        }

        // Shadow

        Fill(x - 33, 426, 70, 104,
            new Color(0, 0, 0, 0.4f));

        // Tires

        Fill(x - 33, 435, 10, 24, Color.black);
        Fill(x + 23, 435, 10, 24, Color.black);

        Fill(x - 33, 485, 10, 24, Color.black);
        Fill(x + 23, 485, 10, 24, Color.black);

        Color body = damageTimer > 0
            ? new Color32(180, 65, 65, 255)
            : new Color32(67, 151, 174, 255);

        Fill(x - 27, 420, 54, 100, body);

        // Hood

        Fill(x - 22, 425, 44, 18,
            new Color32(89, 176, 194, 255));

        // Windows

        Fill(x - 21, 445, 42, 19,
            new Color32(15, 32, 43, 255));

        Fill(x - 21, 485, 42, 16,
            new Color32(15, 32, 43, 255));

        // Roof

        Fill(x - 19, 466, 38, 17,
            new Color32(77, 165, 185, 255));

        // Headlights

        Fill(x - 23, 421, 12, 6,
            new Color32(255, 246, 184, 255));

        Fill(x + 11, 421, 12, 6,
            new Color32(255, 246, 184, 255));

        // Tail lights

        Fill(x - 23, 512, 12, 6, Color.red);
        Fill(x + 11, 512, 12, 6, Color.red);
    }

    // OBSTACLE GRAPHICS

    void DrawObstacles()
    {
        foreach (Obstacle obstacle in obstacles)
        {
            float x = obstacle.x;

            float y = ObstacleScreenY(
                obstacle, distance);

            if (y < -100 || y > 700)
                continue;

            switch (obstacle.type)
            {
                case ObstacleType.Log:
                    DrawLog(x, y);
                    break;

                case ObstacleType.AbandonedCar:
                    DrawAbandonedCar(x, y);
                    break;

                case ObstacleType.Cone:
                    DrawCone(x, y);
                    break;
            }
        }
    }

    // FALLEN LOGS

    void DrawLog(float x, float y)
    {
        Fill(x - 48, y - 10, 96, 20,
            new Color32(112, 72, 40, 255));

        Fill(x - 43, y - 7, 86, 4,
            new Color32(174, 125, 77, 255));

        Fill(x - 43, y + 4, 86, 3,
            new Color32(78, 49, 29, 255));

        Fill(x - 30, y - 1, 25, 2,
            new Color32(80, 50, 30, 255));

        Fill(x + 5, y - 2, 28, 2,
            new Color32(80, 50, 30, 255));

        Fill(x - 48, y - 10, 9, 20,
            new Color32(193, 148, 95, 255));

        Fill(x + 39, y - 10, 9, 20,
            new Color32(193, 148, 95, 255));
    }

    // ABANDONED VEHICLES

    void DrawAbandonedCar(float x, float y)
    {
        // Tires

        Fill(x - 31, y - 32, 8, 20, Color.black);
        Fill(x + 23, y - 32, 8, 20, Color.black);

        Fill(x - 31, y + 20, 8, 20, Color.black);
        Fill(x + 23, y + 20, 8, 20, Color.black);

        // Body

        Fill(x - 27, y - 48, 54, 96,
            new Color32(135, 76, 69, 255));

        // Hood

        Fill(x - 22, y - 43, 44, 17,
            new Color32(157, 95, 85, 255));

        // Windows

        Fill(x - 20, y - 22, 40, 18,
            new Color32(21, 28, 35, 255));

        Fill(x - 20, y + 21, 40, 15,
            new Color32(21, 28, 35, 255));

        // Roof

        Fill(x - 19, y, 38, 17,
            new Color32(150, 86, 76, 255));

        // Damaged hood

        Fill(x - 15, y - 38, 20, 3,
            new Color32(65, 45, 40, 255));

        // Headlights

        Fill(x - 23, y - 46, 12, 5,
            new Color32(130, 130, 130, 255));

        Fill(x + 11, y - 46, 12, 5,
            new Color32(130, 130, 130, 255));

        // Tail lights

        Fill(x - 23, y + 41, 12, 5,
            new Color32(100, 20, 20, 255));

        Fill(x + 11, y + 41, 12, 5,
            new Color32(100, 20, 20, 255));
    }

    // CONSTRUCTION CONES

    void DrawCone(float x, float y)
    {
        Fill(x - 13, y - 13, 26, 26,
            new Color32(45, 45, 45, 255));

        Fill(x - 10, y - 10, 20, 20,
            new Color32(242, 113, 27, 255));

        Fill(x - 7, y - 7, 14, 14,
            new Color32(240, 240, 225, 255));

        Fill(x - 4, y - 4, 8, 8,
            new Color32(242, 113, 27, 255));

        Fill(x - 2, y - 2, 4, 4,
            new Color32(170, 65, 15, 255));
    }

    // COLLISION DEBUGGING

    void DrawOutline(
        float x, float y,
        float w, float h,
        Color color)
    {
        Fill(x, y, w, 2, color);
        Fill(x, y + h - 2, w, 2, color);
        Fill(x, y, 2, h, color);
        Fill(x + w - 2, y, 2, h, color);
    }

    void DrawHitboxes()
    {
        if (!showHitboxes)
            return;

        DrawOutline(
            carX - 23f, 425f,
            46f, 90f, Color.green);

        foreach (Obstacle obstacle in obstacles)
        {
            float y = ObstacleScreenY(
                obstacle, distance);

            if (y < -100 || y > 700)
                continue;

            Vector2 half = ObstacleHalfSize(obstacle);

            DrawOutline(
                obstacle.x - half.x,
                y - half.y,
                half.x * 2f,
                half.y * 2f,
                obstacle.damaged
                    ? Color.gray
                    : Color.red);
        }
    }

    // RAIN GRAPHICS

    void DrawRain()
    {
        if (!showRain || state == State.Victory)
            return;

        float opacity = 0.25f;

        // Rain becomes lighter near the shelter.

        if (section == 2 && distance >= 8900f)
        {
            opacity = Mathf.Lerp(
                0.25f, 0.05f,
                Mathf.InverseLerp(
                    8900f, 9000f, distance));
        }

        foreach (Vector2 drop in rainDrops)
        {
            Fill(drop.x, drop.y, 2, 16,
                new Color(
                    0.7f, 0.85f, 1f, opacity));
        }
    }

    // GAMEPLAY DISPLAY

    void DrawHUD()
    {
        Fill(0, 0, 960, 78, dark);

        Text(18, 8, 260, 26,
            "CAR, STORM, RADIO", textStyle);

        Text(18, 38, 280, 30,
            "LEVEL " + (section + 1) +
            "/3 - " + levelNames[section],
            smallStyle);

        // Vehicle health

        Text(300, 8, 200, 28,
            "VEHICLE: " + (int)health + "%",
            textStyle);

        Fill(300, 45, 165, 8, Color.gray);

        Fill(300, 45,
            165 * health / 100f, 8,
            health > 40 ? accent : Color.red);

        // Level distance

        float levelDistance = Mathf.Clamp(
            distance - section * sectionLength,
            0f, sectionLength);

        Text(510, 8, 260, 28,
            Mathf.CeilToInt(
                sectionLength - levelDistance)
            + " m LEFT IN LEVEL", textStyle);

        Fill(510, 45, 200, 8, Color.gray);

        Fill(510, 45,
            200 * levelDistance / sectionLength,
            8, accent);

        if (Button(810, 16, 130, "PAUSE"))
            PauseGame();

        // Speed display

        Fill(20, 465, 210, 115, dark);

        Text(35, 475, 180, 24,
            "CURRENT SPEED", smallStyle);

        Text(35, 500, 180, 40,
            Mathf.RoundToInt(speed * 36f)
            + " km/h", headingStyle);

        Text(35, 545, 190, 25,
            Mathf.CeilToInt(destination - distance)
            + " m TO SHELTER", smallStyle);

        // Total progress

        Fill(735, 465, 205, 115, dark);

        Text(750, 475, 175, 25,
            "TOTAL PROGRESS", smallStyle);

        Text(750, 500, 175, 25,
            Mathf.FloorToInt(distance)
            + " / 9000 m", textStyle);

        Fill(750, 530, 175, 7, Color.gray);

        Fill(750, 530,
            175 * distance / destination,
            7, accent);

        // Next radio message

        if (nextRadio <= 8)
        {
            float remaining = Mathf.Max(
                0f, nextRadio * radioInterval - distance);

            Text(750, 545, 180, 30,
                "NEXT RADIO: " +
                Mathf.CeilToInt(remaining) + " m",
                smallStyle);
        }
        else
        {
            Text(750, 545, 180, 30,
                "SHELTER AHEAD", smallStyle);
        }

        if (speed < 0.1f)
        {
            Fill(350, 550, 260, 30, dark);

            Text(370, 554, 240, 25,
                "HOLD W / UP TO DRIVE",
                smallStyle);
        }

        if (damageTimer > 0)
        {
            Fill(290, 95, 380, 45,
                new Color(0.5f, 0.05f, 0.05f, 0.9f));

            Text(310, 100, 350, 40,
                "VEHICLE DAMAGED -20%",
                headingStyle);
        }

        // Final shelter notification

        if (section == 2 && distance >= 8850f)
        {
            Fill(310, 90, 340, 55,
                new Color(0.05f, 0.25f, 0.15f, 0.95f));

            Text(330, 95, 310, 25,
                "EMERGENCY SHELTER AHEAD",
                textStyle);

            Text(355, 120, 260, 22,
                "CONTINUE TOWARD THE ENTRANCE",
                smallStyle);
        }
    }

    // MENU BACKGROUND

    void DrawPanel()
    {
        Fill(0, 0, 960, 600,
            new Color(0, 0, 0, 0.65f));

        Fill(70, 45, 470, 510, dark);

        Fill(70, 45, 5, 510, accent);
    }

    // MAIN MENU

    void DrawMenu()
    {
        Text(100, 75, 400, 30,
            "A DRIVING SURVIVAL GAME",
            smallStyle);

        Text(100, 115, 410, 210,
            "CAR,\nSTORM,\nRADIO.",
            titleStyle);

        Text(100, 325, 400, 55,
            "Keep driving. Question every signal.",
            textStyle);

        if (Button(100, 385, 400, "START GAME"))
            StartSection(0);

        if (Button(100, 435, 400, "HOW TO PLAY"))
            state = State.Instructions;

        if (Button(100, 485, 400, "SETTINGS"))
            state = State.Settings;
    }

    // INSTRUCTIONS SCREEN

    void DrawInstructions()
    {
        Text(100, 85, 400, 50,
            "HOW TO PLAY", headingStyle);

        Text(100, 140, 400, 230,
            "W / UP - Accelerate\n\n" +
            "S / DOWN - Brake\n\n" +
            "A / D or Arrows - Steer\n\n" +
            "1 / 2 - Choose radio response\n\n" +
            "ESC - Pause or resume\n\n" +
            "R - Restart current level",
            textStyle);

        Text(100, 375, 400, 105,
            "Survive three 3,000-meter levels.\n" +
            "Avoid logs, abandoned cars and cones.\n" +
            "Radio messages arrive every 1,000 meters.\n" +
            "Reach the emergency shelter to win.",
            smallStyle);

        if (Button(100, 490, 400, "BACK"))
            state = State.Menu;
    }

    // SETTINGS SCREEN

    void DrawSettings()
    {
        Text(100, 85, 400, 50,
            "SETTINGS", headingStyle);

        Text(100, 145, 400, 30,
            "Rain volume: " +
            Mathf.RoundToInt(rainVolume * 100) + "%",
            textStyle);

        rainVolume = GUI.HorizontalSlider(
            new Rect(100, 180, 400, 25),
            rainVolume, 0, 1);

        Text(100, 210, 400, 30,
            "Engine volume: " +
            Mathf.RoundToInt(engineVolume * 100) + "%",
            textStyle);

        engineVolume = GUI.HorizontalSlider(
            new Rect(100, 245, 400, 25),
            engineVolume, 0, 1);

        Text(100, 275, 400, 30,
            "Sound effects: " +
            Mathf.RoundToInt(effectsVolume * 100) + "%",
            textStyle);

        effectsVolume = GUI.HorizontalSlider(
            new Rect(100, 310, 400, 25),
            effectsVolume, 0, 1);

        showRain = GUI.Toggle(
            new Rect(100, 350, 400, 25),
            showRain, " Enable rain graphics");

        enableThunder = GUI.Toggle(
            new Rect(100, 385, 400, 25),
            enableThunder,
            " Enable thunder and lightning");

        showHitboxes = GUI.Toggle(
            new Rect(100, 420, 400, 25),
            showHitboxes,
            " Show collision boundaries");

        if (Button(100, 490, 400, "BACK"))
            state = State.Menu;
    }

    // RADIO TRANSMISSION SCREEN

    void DrawRadio()
    {
        Text(100, 75, 400, 30,
            "INCOMING RADIO TRANSMISSION",
            smallStyle);

        Text(100, 105, 400, 30,
            "SIGNAL " + (radioIndex + 1) +
            "/8 | " +
            ((radioIndex + 1) * 1000) + " m",
            smallStyle);

        Text(100, 150, 400, 180,
            radioMessages[radioIndex],
            headingStyle);

        Text(100, 340, 400, 30,
            "Choose your response:",
            textStyle);

        if (Button(
            100, 390, 400,
            "1 - " + radioChoices[radioIndex, 0]))
        {
            ChooseRadio(0);
        }
        else if (Button(
            100, 450, 400,
            "2 - " + radioChoices[radioIndex, 1]))
        {
            ChooseRadio(1);
        }
    }

    // PAUSE SCREEN

    void DrawPause()
    {
        Text(100, 100, 400, 60,
            "GAME PAUSED", headingStyle);

        if (Button(100, 210, 400, "RESUME"))
            state = previousState;

        if (Button(100, 270, 400, "RESTART LEVEL"))
            StartSection(section);

        if (Button(100, 330, 400, "MAIN MENU"))
            OpenMenu();
    }

    // CHECKPOINT SCREEN

    void DrawCheckpoint()
    {
        Text(100, 95, 400, 70,
            "CHECKPOINT REACHED",
            headingStyle);

        Text(100, 180, 400, 145,
            "You completed Level " + (section + 1) +
            ".\n\nDistance traveled: " +
            Mathf.RoundToInt(distance) +
            " meters.\n\nYour vehicle will be restored.",
            textStyle);

        if (Button(100, 350, 400, "NEXT LEVEL"))
            StartSection(section + 1);

        if (Button(100, 410, 400, "MAIN MENU"))
            OpenMenu();
    }

    // GAME OVER SCREEN

    void DrawGameOver()
    {
        Text(100, 95, 400, 70,
            "VEHICLE DISABLED",
            headingStyle);

        Text(100, 180, 400, 150,
            "Your vehicle suffered too much damage.\n\n" +
            "Distance traveled: " +
            Mathf.FloorToInt(distance) +
            " meters.\n\nRestart this level and try again.",
            textStyle);

        if (Button(100, 350, 400, "RESTART LEVEL"))
            StartSection(section);

        if (Button(100, 410, 400, "MAIN MENU"))
            OpenMenu();
    }

    // VICTORY SCREEN

    void DrawVictory()
    {
        // Keep the shelter visible on the right.

        Fill(15, 65, 360, 470,
            new Color32(12, 32, 26, 245));

        Fill(15, 65, 5, 470, accent);

        Text(40, 90, 310, 30,
            "MISSION COMPLETE", smallStyle);

        Text(40, 130, 310, 100,
            "SHELTER\nREACHED", headingStyle);

        Text(40, 235, 310, 85,
            "You survived the storm and reached " +
            "the emergency shelter safely.",
            textStyle);

        Text(40, 320, 310, 30,
            "DISTANCE: 9,000 METERS",
            smallStyle);

        Text(40, 350, 310, 30,
            "FINAL VEHICLE HEALTH: " +
            (int)health + "%", smallStyle);

        Text(40, 380, 310, 30,
            "ALL THREE LEVELS COMPLETED",
            smallStyle);

        if (Button(40, 425, 310, "PLAY AGAIN"))
            StartSection(0);

        if (Button(40, 475, 310, "MAIN MENU"))
            OpenMenu();
    }

    // RENDER THE ENTIRE GAME

    void OnGUI()
    {
        SetupStyles();

        Matrix4x4 old = GUI.matrix;

        float scale = Mathf.Min(
            Screen.width / 960f,
            Screen.height / 600f);

        Fill(
            0, 0,
            Screen.width,
            Screen.height,
            dark);

        GUI.matrix = Matrix4x4.TRS(
            new Vector3(
                (Screen.width - 960f * scale) / 2f,
                (Screen.height - 600f * scale) / 2f,
                0),
            Quaternion.identity,
            new Vector3(scale, scale, 1));

        DrawRoad();
        DrawObstacles();
        DrawShelter();
        DrawCar();
        DrawRain();

        if (lightningFlash > 0)
        {
            Fill(0, 0, 960, 600,
                new Color(1, 1, 1, lightningFlash));
        }

        DrawHitboxes();

        if (state == State.Driving)
        {
            DrawHUD();
        }
        else if (state == State.Victory)
        {
            DrawVictory();
        }
        else
        {
            DrawPanel();

            switch (state)
            {
                case State.Menu:
                    DrawMenu();
                    break;

                case State.Instructions:
                    DrawInstructions();
                    break;

                case State.Settings:
                    DrawSettings();
                    break;

                case State.Radio:
                    DrawRadio();
                    break;

                case State.Pause:
                    DrawPause();
                    break;

                case State.Checkpoint:
                    DrawCheckpoint();
                    break;

                case State.GameOver:
                    DrawGameOver();
                    break;
            }
        }

        GUI.matrix = old;
    }
}