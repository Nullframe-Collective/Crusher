using Il2Cpp;
using UnityEngine;
using Random = UnityEngine.Random;
using Object = UnityEngine.Object;

namespace Crusher;

internal sealed class KingFrostLook : CrLook
{
    internal static Vector3 HelmetOffset = new(0f, 0.42f, 0.12f);
    internal static float HelmetYaw = 180f;
    internal static Quaternion HeadFrame = Quaternion.LookRotation(Vector3.up, Vector3.left);
    internal static float HelmetHeight = 0.95f;
    internal static Vector3 HelmetStretch = new(1.12f, 1f, 1.08f);
    internal static Vector3 EyeLeft = new(-0.075f, -0.312f, -0.205f);
    internal static Vector3 EyeRight = new(0.069f, -0.312f, -0.205f);
    internal static float EyeLightLift = 0.06f;
    internal static float HungerChance = 0.1f;
    internal static Vector2 EyeGlow = new(0.08f, 0.055f);
    internal static float EyeSlant = 0.3f;
    internal static Vector3 TrailDirection = new(0.35f, 0.6f, -0.7f);
    internal static Vector2 SmokeSize = new(1f, 2f);
    internal static float SmokeJitter = 0.01f;
    internal static Vector3 ModelPosition = new(-0.0021f, -0.1072f, -0.0236f);
    internal static Vector3 ModelEuler = new(72.2123f, 0f, 0f);
    internal static Vector3 ModelScale = new(1.2727f, 1.4382f, 1f);
    internal static Color EyeColor = new(0.45f, 0.78f, 1f, 1f);
    internal static Color SwordEmission = new(0.35f, 0.75f, 1.6f, 1f);
    internal static Color SwordFlash = new(1.3f, 2f, 3f, 1f);
    internal static Vector3 SwordPosition = new(0f, 0f, 0f);
    internal static Vector3 SwordEuler = new(0f, 90f, 0f);
    internal static float SwordLength = 1.3f;
    internal static Vector3 ViewSwordPosition = new(-0.0134f, 0.0027f, 0.0208f);
    internal static Vector3 ViewSwordEuler = new(1.2f, 40.1f, 57.9f);
    internal static float ViewSwordLength = 0.9f;
    internal static float ViewSwordTilt = 12f;
    internal static Quaternion RestBoneRotation = new(-0.21084f, -0.00412f, -0.26931f, 0.93968f);

    private static readonly Color Ice = new(0.55f, 0.85f, 1f, 1f);
    private static readonly Color IceSoft = new(0.6f, 0.85f, 1f, 0.55f);
    private static readonly Color Blood = new(1f, 0.12f, 0.1f, 1f);

    private readonly List<Renderer> _hidden = new();
    private readonly List<Renderer> _hats = new();
    private readonly CrGlow _swordGlow = new();
    private readonly CrGlow _viewGlow = new();
    private PlayerNetworkController _avatar;
    private bool _local;
    private GameObject _helmet;
    private Transform _head;
    private GameObject _sword;
    private GameObject _viewSword;
    private Transform _swordTip;
    private Transform _viewTip;
    private Animation _viewAnimation;
    private Vector3 _viewHold;
    private readonly List<Transform> _eyes = new();
    private readonly Vector3[] _spots = new Vector3[2];
    private readonly Vector3[] _smoke = new Vector3[2];
    private static Texture2D _almond;
    private Transform _model;
    private Transform _eyeRoot;
    private Material _eyeGlow;
    private float _front = 1f;
    private float _nextSmoke;
    private WeaponScript _iconWeapon;
    private Texture2D _iconOriginal;
    private MaterialPropertyBlock _block;
    private float _swingAt = -10f;
    private bool _settle;
    private Light _eyeLight;
    private Light _swordLight;
    private Light _viewLight;
    private Material _invisible;
    private Renderer _viewKatana;
    private Material[] _viewKatanaMaterials;
    private AudioSource _hum;
    private AudioSource _prep;
    private readonly List<AudioSource> _muted = new();
    private float _muteAt;
    private bool _wrath;
    private float _nextMist;
    private bool _dashing;
    private Vector3 _dashLast;

    internal override void Attach(PlayerNetworkController avatar, bool local)
    {
        _avatar = avatar;
        _local = local;
    }

    internal override void Update(CrView view, PlayerNetworkController avatar)
    {
        if (!avatar)
        {
            return;
        }

        if (!_helmet)
        {
            Transform head = Node(avatar.transform, "Bip001 Head");
            if (head)
            {
                _head = head;
                _helmet = CrAssets.Spawn("kingfrost.helmet", head);
                if (_helmet)
                {
                    Layer(_helmet, Mesh(avatar.transform)?.gameObject.layer ?? avatar.gameObject.layer);
                    _model = _helmet.transform.Find("Model");
                    if (_model)
                    {
                        _model.localPosition = ModelPosition;
                        _model.localEulerAngles = ModelEuler;
                        _model.localScale = ModelScale;
                    }

                    Eyes();
                }
            }
        }

        Hats(avatar);
        Silence(avatar);
        Transform holder = ThirdPersonKatana(avatar.transform);
        Transform grip = holder ? Node(holder, "KATANAVWEAP") ?? holder : null;
        if (grip && (!_sword || _sword.transform.parent != grip))
        {
            if (_sword)
            {
                Object.Destroy(_sword);
            }

            _sword = CrAssets.Spawn("kingfrost.sword", grip);
            if (_sword)
            {
                Layer(_sword, holder.gameObject.layer);
                _swordTip = Tip(_sword.transform);
                _swordLight = AddLight(_swordTip, Ice, 2.5f, 1.4f);
            }
        }

        if (_sword)
        {
            _sword.transform.localPosition = SwordPosition;
            _sword.transform.localEulerAngles = SwordEuler;
            _sword.transform.localScale = Vector3.one * SwordLength * avatar.transform.localScale.x / Mathf.Max(0.0001f, Average(grip.lossyScale));
            HideKatana(holder);
        }

        if (_local)
        {
            ViewSword(avatar);
        }

        bool wrath = view.State.Wrath && view.Phase == CrPhase.Playing;
        _wrath = wrath;
        Whoosh(view, avatar);
        _swordGlow.Set(_sword ? _sword.GetComponentsInChildren<Renderer>().ToList() : new List<Renderer>(), wrath ? GlowStyle.Wrath : null);
        _viewGlow.Set(_viewSword ? _viewSword.GetComponentsInChildren<Renderer>().ToList() : new List<Renderer>(), wrath ? GlowStyle.Wrath : null);
        Color glow = wrath ? Blood : Ice;
        float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * (wrath ? 9f : 2.5f));
        if (_swordLight)
        {
            _swordLight.color = glow;
            _swordLight.intensity = (wrath ? 3.5f : 2f) * pulse;
        }

        if (_viewLight)
        {
            _viewLight.color = glow;
            _viewLight.intensity = (wrath ? 2.2f : 1.1f) * pulse;
        }

        SwordShine();
        if (!_hum && view.Phase == CrPhase.Playing)
        {
            _hum = CrAudio.Loop("sword_hum", avatar.transform, _local ? 0f : 18f, _local ? 0.18f : 0.4f);
        }

        Particles(wrath);
    }

    internal override void LateUpdate(CrView view)
    {
        if (_local && _viewAnimation)
        {
            bool firing = _viewAnimation.IsPlaying("fire");
            if (_settle && !firing && _viewAnimation["idle"])
            {
                _viewAnimation.Play("idle");
            }

            _settle = firing;
        }

        if (_local && _viewSword && _viewAnimation)
        {
            Rest();
        }

        if (_helmet && _avatar && _head && _helmet.transform.parent == _head)
        {
            float scale = _avatar.transform.localScale.x / Mathf.Max(0.0001f, Average(_head.lossyScale));
            _helmet.transform.localPosition = HeadFrame * HelmetOffset * scale;
            _helmet.transform.localRotation = HeadFrame * Quaternion.Euler(0f, HelmetYaw, 0f);
            _helmet.transform.localScale = HelmetStretch * (HelmetHeight * scale);
        }

        Camera camera = GameAccess.ViewCamera();
        if (camera && _helmet && _eyeRoot && _eyes.Count == 2)
        {
            GlowEyes(camera);
            EyeSmoke();
        }
    }

    private void EyeSmoke()
    {
        float now = Time.time;
        if (_local || now < _nextSmoke)
        {
            return;
        }

        _nextSmoke = now + 0.035f;
        float size = _avatar ? _avatar.transform.localScale.x : 1f;
        for (int i = 0; i < _eyes.Count; i++)
        {
            Transform eye = _eyes[i];
            if (eye && eye.gameObject.activeInHierarchy)
            {
                Vector3 drift = _smoke[i] * (Random.Range(0.25f, 0.45f) * size) + Vector3.up * (0.12f * size) + Random.insideUnitSphere * (SmokeJitter * size);
                CrFx.Emit("smoke", _spots[i], drift, EyeGlow.y * SmokeSize.x * size, EyeGlow.x * SmokeSize.y * size, Random.Range(0.9f, 1.3f),
                    new Color(0.5f, 0.8f, 1f, 0.28f * Mathf.Lerp(0.45f, 1f, _front)), 0f, FxMode.Billboard, true, 0.6f, -1, _head);
            }
        }
    }

    private void GlowEyes(Camera camera)
    {
        Transform frame = _helmet.transform;
        float size = _avatar ? _avatar.transform.localScale.x : 1f;
        float facing = Mathf.Sign(EyeLeft.z);
        Vector3 face = frame.TransformDirection(new Vector3(0f, 0f, facing));
        Vector3 center = frame.TransformPoint((EyeLeft + EyeRight) * 0.5f);
        Vector3 look = (camera.transform.position - center).normalized;
        float front = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.25f, 0.55f, Vector3.Dot(face, look)));
        float breath = 0.93f + 0.07f * Mathf.Sin(Time.time * 1.3f);
        for (int i = 0; i < 2; i++)
        {
            Vector3 local = i == 0 ? EyeLeft : EyeRight;
            float side = local.x < 0f ? -1f : 1f;
            Vector3 eye = frame.TransformPoint(local) + face * (0.02f * size);
            Vector3 slant = frame.TransformDirection(new Vector3(side, EyeSlant, 0f)).normalized;
            float haze = 1f - front;
            Face(_eyes[i], eye, slant, camera, new Vector2(EyeGlow.x * (1f + 0.3f * haze), EyeGlow.y * (1f + 0.8f * haze)) * (size * breath));
            _spots[i] = eye;
            _smoke[i] = frame.TransformDirection(new Vector3(side * TrailDirection.x, TrailDirection.y, -facing * TrailDirection.z)).normalized;
        }

        _front = front;
        _eyeGlow.SetColor("_Color", EyeColor * (Mathf.Lerp(0.25f, 1f, front) * breath));
        if (_eyeLight)
        {
            _eyeLight.transform.position = frame.TransformPoint((EyeLeft + EyeRight) * 0.5f + Vector3.up * EyeLightLift);
            _eyeLight.intensity = Mathf.Lerp(0.5f, 1.6f, front) * breath;
        }
    }

    private static void Face(Transform quad, Vector3 position, Vector3 axis, Camera camera, Vector2 size)
    {
        Vector3 view = position - camera.transform.position;
        Vector3 normal = view - axis * Vector3.Dot(view, axis);
        if (normal.sqrMagnitude < 0.000001f)
        {
            normal = camera.transform.forward;
        }

        normal.Normalize();
        quad.SetPositionAndRotation(position, Quaternion.LookRotation(normal, Vector3.Cross(normal, axis)));
        Vector3 parent = quad.parent ? quad.parent.lossyScale : Vector3.one;
        quad.localScale = new Vector3(size.x / Mathf.Max(0.0001f, Mathf.Abs(parent.x)), size.y / Mathf.Max(0.0001f, Mathf.Abs(parent.y)), 1f);
    }

    private void SwordShine()
    {
        float now = Time.time;
        if (_local && _viewAnimation && _viewAnimation.IsPlaying("fire"))
        {
            AnimationState fire = _viewAnimation["fire"];
            if (fire && fire.normalizedTime < 0.25f)
            {
                _swingAt = Mathf.Max(_swingAt, now - fire.normalizedTime * fire.length);
            }
        }

        float flash = Mathf.Clamp01(1f - (now - _swingAt) / 0.5f);
        flash *= flash;
        float blink = 0.35f + 0.85f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(now * 3.4f), 2f);
        Color color = SwordEmission * blink + SwordFlash * (flash * 2.2f);
        color.a = 1f;
        _block ??= new MaterialPropertyBlock();
        foreach (GameObject sword in new[] { _sword, _viewSword })
        {
            if (!sword)
            {
                continue;
            }

            foreach (Renderer renderer in sword.GetComponentsInChildren<Renderer>())
            {
                renderer.GetPropertyBlock(_block);
                _block.SetColor("_EmissionColor", color);
                renderer.SetPropertyBlock(_block);
            }
        }

        if (_swordLight && !_wrath)
        {
            _swordLight.intensity *= 1f + flash * 2f;
        }

        if (_viewLight && !_wrath)
        {
            _viewLight.intensity *= 1f + flash * 2f;
        }
    }

    internal override void OnEvent(CrView view, CrMessage message)
    {
        PlayerNetworkController boss = view.CrusherAvatar();
        Vector3 point = message.Point;
        switch (message.Action)
        {
            case "superjump":
                CrAudio.Play3D("superjump", point, 1f, 45f);
                CrFx.Burst("frost", point + Vector3.up * 0.3f, 14, 6f, 1.1f, 0.7f, IceSoft);
                CrFx.Ring(point, 3f, Ice, 0.5f);
                break;
            case "slam":
                if (boss)
                {
                    CrAudio.Attach3D("slam", boss.transform, 0.9f, 50f, 4f);
                }

                break;
            case "land":
                CrAudio.Play3D("touchdown", point, 0.6f, 45f, 1f, 6f);
                CrFx.Burst("smoke", point + Vector3.up * 0.3f, 10, 4f, 1.4f, 0.9f, new Color(0.8f, 0.9f, 1f, 0.35f), 0f, false);
                break;
            case "touchdown":
                CrAudio.Play3D("touchdown", point, Mathf.Lerp(0.35f, 0.6f, Mathf.InverseLerp(6f, 25f, message.A)), 40f, 1f, 5f);
                break;
            case "sword_hit":
                CrAudio.Play3D("sword_hit", point, 1f, 40f, 1f, 4f);
                break;
            case "wrath_ready":
                if (message.A < HungerChance && CrAssets.Sound("frostmourne_hungers"))
                {
                    CrAudio.Play2D("frostmourne_hungers", 0.6f);
                }
                else if (_local)
                {
                    CrAudio.Play2D("wrath_ready", 0.9f);
                }
                else if (boss)
                {
                    CrAudio.Play3D("wrath_ready", boss.transform.position, 0.8f, 40f);
                }

                break;
            case "stomp":
                CrAudio.Play3D("stomp", point, 1f, 40f);
                CrFx.Ring(point - Vector3.up * 1.7f, 2.5f, Ice, 0.4f);
                CrFx.Burst("frost", point, 10, 5f, 0.8f, 0.5f, IceSoft);
                break;
            case "prep":
                StopPrep();
                if (boss)
                {
                    _prep = CrAudio.Loop("charge_prep", boss.transform, _local ? 0f : 30f, 0.7f);
                }

                break;
            case "unprep":
                StopPrep();
                break;
            case "dash":
                StopPrep();
                _dashing = true;
                if (boss)
                {
                    CrAudio.Attach3D("charge_dash", boss.transform, 1f, 55f, 5f);
                }

                CrFx.Burst("smoke", point + Vector3.up * 1.6f, 10, 4f, 1.6f, 0.6f, new Color(1f, 1f, 1f, 0.22f), 0f, false, 0.8f);
                break;
            case "undash":
                StopPrep();
                _dashing = false;
                if (message.A > 0.5f)
                {
                    CrAudio.Play3D("charge_hit", point, 0.9f, 40f, 0.8f);
                    CrFx.Burst("frost", point + Vector3.up * 2f, 16, 6f, 1f, 0.6f, IceSoft);
                    CrFx.Sparks(point + Vector3.up * 2f, 10, 8f, Ice);
                }

                break;
            case "charge_hit":
                CrAudio.Play3D("charge_hit", point, 1f, 45f);
                CrFx.Burst("frost", point, 16, 7f, 1f, 0.6f, IceSoft);
                CrFx.Sparks(point, 12, 9f, Ice);
                break;
            case "shatter":
                CrAudio.Play3D("shatter", point, 1f, 100f, 1f, 14f);
                CrAudio.Play3D("shatter_wave", point, 0.7f, 50f, 1f, CrHost.ShatterRadius);
                CrFx.Ring(point, CrHost.ShatterRadius, IceSoft, 0.6f);
                CrIce.Shatter(point, CrHost.ShatterRadius, boss ? boss.transform : null);
                CrFx.Burst("smoke", point + Vector3.up * 0.5f, 16, 7f, 2.2f, 1.2f, new Color(0.85f, 0.93f, 1f, 0.3f), 0f, false, 1f);
                CrFx.Burst("frost", point + Vector3.up * 0.4f, 14, 9f, 0.9f, 0.7f, IceSoft);
                break;
            case "wrath_hit":
                CrAudio.Play3D("wrath_hit", point, 1f, 70f);
                CrFx.Ring(point - Vector3.up * 0.9f, CrHost.WrathRadius, Blood, 0.6f);
                CrFx.Burst("core", point, 12, 8f, 1.2f, 0.5f, Blood);
                CrFx.Sparks(point, 30, 12f, new Color(1f, 0.35f, 0.25f), 0.6f);
                break;
            case "swing":
                _swingAt = Time.time;
                if (boss)
                {
                    CrAudio.Attach3D("sword_swing", boss.transform, 0.9f, 40f, 4f);
                }

                if (!_local && _swordTip)
                {
                    CrFx.Burst("smoke", _swordTip.position, 6, 2f, 0.5f, 0.5f, new Color(0.75f, 0.9f, 1f, 0.2f));
                }

                break;
        }
    }

    private void Whoosh(CrView view, PlayerNetworkController avatar)
    {
        Vector3 position = avatar.transform.position;
        Vector3 moved = position - _dashLast;
        _dashLast = position;
        if (!_dashing || view.Phase != CrPhase.Playing || moved.sqrMagnitude < 0.0025f || moved.sqrMagnitude > 25f)
        {
            return;
        }

        Vector3 direction = moved.normalized;
        Vector3 side = Vector3.Cross(direction, Vector3.up);
        side = side.sqrMagnitude > 0.01f ? side.normalized : Vector3.right;
        Vector3 lift = Vector3.Cross(side, direction);
        float size = avatar.transform.localScale.x;
        float length = Mathf.Clamp(moved.magnitude * 3f, 1.5f, 4f) * size * 0.6f;
        for (int i = 0; i < 3; i++)
        {
            Vector2 ring = Random.insideUnitCircle.normalized * (Random.Range(0.5f, 1.2f) * size);
            Vector3 start = position + Vector3.up * size + side * ring.x + lift * ring.y + direction * (Random.Range(-0.3f, 0.8f) * size);
            CrFx.Emit("spark", start, Vector3.zero, Random.Range(0.05f, 0.1f) * size, 0f, Random.Range(0.16f, 0.26f), new Color(1f, 1f, 1f, 0.5f), 0f, FxMode.Beam, true, 0f, -1, null, start - direction * length);
        }
    }

    private void Silence(PlayerNetworkController avatar)
    {
        if (Time.time < _muteAt)
        {
            return;
        }

        _muteAt = Time.time + 1f;
        foreach (AudioSource source in avatar.GetComponentsInChildren<AudioSource>(true))
        {
            if (source && source.gameObject.name == "Katana" && !source.mute)
            {
                source.mute = true;
                _muted.Add(source);
            }
        }
    }

    internal override void Detach()
    {
        foreach (AudioSource source in _muted)
        {
            if (source)
            {
                source.mute = false;
            }
        }

        _muted.Clear();
        _muteAt = 0f;
        _dashing = false;
        StopPrep();
        _swordGlow.Clear();
        _viewGlow.Clear();
        foreach (Renderer renderer in _hidden.Concat(_hats))
        {
            if (renderer)
            {
                renderer.enabled = true;
            }
        }

        _hidden.Clear();
        _hats.Clear();
        if (_viewKatana && _viewKatanaMaterials != null)
        {
            _viewKatana.sharedMaterials = _viewKatanaMaterials;
        }

        if (_iconWeapon && _iconOriginal)
        {
            _iconWeapon.DIJMHPHOEMD = _iconOriginal;
        }

        _iconWeapon = null;
        _iconOriginal = null;
        foreach (Object item in new Object[] { _helmet, _sword, _viewSword, _hum ? _hum.gameObject : null, _invisible, _eyeRoot ? _eyeRoot.gameObject : null, _eyeGlow })
        {
            if (item)
            {
                Object.Destroy(item);
            }
        }

        _eyes.Clear();
        _eyeRoot = null;
        _eyeGlow = null;
        _model = null;
        _helmet = null;
        _head = null;
        _sword = null;
        _viewSword = null;
        _viewAnimation = null;
        _viewHold = Vector3.zero;
        _hum = null;
    }

    private void StopPrep()
    {
        if (_prep)
        {
            Object.Destroy(_prep.gameObject);
        }

        _prep = null;
    }

    private void Particles(bool wrath)
    {
        float now = Time.time;
        if (now >= _nextMist)
        {
            _nextMist = now + 0.08f;
            Transform tip = _local ? null : _swordTip;
            if (tip && tip.gameObject.activeInHierarchy && Random.value < 0.5f)
            {
                Vector3 along = Vector3.Lerp(tip.parent ? tip.parent.position : tip.position, tip.position, Random.value);
                CrFx.Emit("smoke", along, Random.insideUnitSphere * 0.08f + Vector3.down * 0.25f, 0.08f, 0.3f, 0.9f, wrath ? new Color(1f, 0.25f, 0.2f, 0.16f) : new Color(0.75f, 0.9f, 1f, 0.14f), 0.2f, FxMode.Billboard, true, 0.8f);
            }
        }
    }

    private void Rest()
    {
        Transform sword = _viewSword.transform;
        Transform bone = sword.parent;
        Transform rig = _viewAnimation.transform;
        if (!bone)
        {
            return;
        }

        float follow = 0f;
        AnimationState fire = _viewAnimation["fire"];
        if (fire && _viewAnimation.IsPlaying("fire") && fire.weight > 0f)
        {
            float time = Mathf.Clamp01(fire.normalizedTime);
            follow = Mathf.SmoothStep(0f, 1f, time / 0.12f) * (1f - Mathf.SmoothStep(0f, 1f, (time - 0.85f) / 0.15f));
        }

        Quaternion grip = Quaternion.Euler(ViewSwordEuler);
        if (follow >= 1f)
        {
            sword.localPosition = ViewSwordPosition;
            sword.localRotation = grip;
            return;
        }

        Matrix4x4 rest = bone.worldToLocalMatrix * rig.localToWorldMatrix * Matrix4x4.Rotate(RestBoneRotation);
        Quaternion rotation = Quaternion.Slerp(Quaternion.LookRotation(rest.GetColumn(2), rest.GetColumn(1)) * grip, grip, follow);
        Vector3 hold = _viewHold * sword.localScale.x;
        sword.localRotation = rotation;
        sword.localPosition = ViewSwordPosition + grip * hold - rotation * hold;
        Camera camera = GameAccess.ViewCamera();
        if (camera && ViewSwordTilt != 0f)
        {
            Vector3 pivot = sword.TransformPoint(_viewHold);
            Quaternion turn = Quaternion.AngleAxis(ViewSwordTilt * (1f - follow), camera.transform.right);
            sword.SetPositionAndRotation(pivot + turn * (sword.position - pivot), turn * sword.rotation);
        }
    }

    private void ViewSword(PlayerNetworkController avatar)
    {
        WeaponManager manager = GameAccess.Weapons(avatar);
        WeaponScript katana = null;
        if (manager && manager.DAFBIPEPFBC != null)
        {
            foreach (WeaponScript weapon in manager.DAFBIPEPFBC)
            {
                if (weapon && weapon.gameObject.name == "Katana")
                {
                    katana = weapon;
                    break;
                }
            }
        }

        if (!katana)
        {
            return;
        }

        Texture2D icon = CrAssets.Fx("sword_icon");
        if (icon && katana.DIJMHPHOEMD != icon)
        {
            if (_iconWeapon != katana)
            {
                if (_iconWeapon && _iconOriginal)
                {
                    _iconWeapon.DIJMHPHOEMD = _iconOriginal;
                }

                _iconWeapon = katana;
                _iconOriginal = katana.DIJMHPHOEMD;
            }

            katana.DIJMHPHOEMD = icon;
        }

        Transform wrist = Node(katana.transform, "KATANA") ?? Node(katana.transform, "EAIcopyright2007_R_wrist");
        if (wrist && (!_viewSword || _viewSword.transform.parent != wrist))
        {
            if (_viewSword)
            {
                Object.Destroy(_viewSword);
            }

            _viewSword = CrAssets.Spawn("kingfrost.sword", wrist);
            if (_viewSword)
            {
                Layer(_viewSword, katana.gameObject.layer);
                foreach (Renderer renderer in _viewSword.GetComponentsInChildren<Renderer>())
                {
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }

                _viewTip = Tip(_viewSword.transform);
                Transform handle = Node(_viewSword.transform, "Grip");
                MeshFilter filter = handle ? handle.GetComponent<MeshFilter>() : null;
                _viewHold = filter && filter.sharedMesh ? _viewSword.transform.InverseTransformPoint(handle.TransformPoint(filter.sharedMesh.bounds.center)) : Vector3.zero;
                _viewLight = AddLight(_viewTip, Ice, 1.2f, 0.8f);
                _viewLight.cullingMask = 1 << katana.gameObject.layer;
            }
        }

        if (_viewSword)
        {
            _viewAnimation = katana.GetComponentInChildren<Animation>();
            _viewSword.transform.localPosition = ViewSwordPosition;
            _viewSword.transform.localEulerAngles = ViewSwordEuler;
            _viewSword.transform.localScale = Vector3.one * ViewSwordLength / Mathf.Max(0.0001f, Average(wrist.lossyScale));
        }

        foreach (Renderer renderer in katana.GetComponentsInChildren<Renderer>(true))
        {
            var skinned = renderer.TryCast<SkinnedMeshRenderer>();
            if (!skinned || renderer.name != "Mesh1")
            {
                continue;
            }

            if (_viewKatana != renderer)
            {
                _viewKatana = renderer;
                _viewKatanaMaterials = renderer.sharedMaterials.ToArray();
            }

            Material[] slots = renderer.sharedMaterials.ToArray();
            bool changed = false;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] && slots[i].name.StartsWith("gun_D") && slots[i] != Invisible())
                {
                    slots[i] = Invisible();
                    changed = true;
                }
            }

            if (changed)
            {
                renderer.sharedMaterials = slots;
            }
        }
    }

    private Material Invisible()
    {
        if (_invisible)
        {
            return _invisible;
        }

        Material template = CrAssets.Material("alpha");
        _invisible = template ? new Material(template) { hideFlags = HideFlags.HideAndDontSave, name = "CrInvisible" } : null;
        if (_invisible)
        {
            _invisible.SetColor("_Color", new Color(0f, 0f, 0f, 0f));
        }

        return _invisible;
    }

    private void HideKatana(Transform holder)
    {
        if (!holder)
        {
            return;
        }

        foreach (Renderer renderer in holder.GetComponentsInChildren<Renderer>(true))
        {
            if (_sword && renderer.transform.IsChildOf(_sword.transform))
            {
                continue;
            }

            if (renderer.enabled)
            {
                renderer.enabled = false;
                _hidden.Add(renderer);
            }
        }
    }

    private void Eyes()
    {
        Material additive = CrAssets.Material("additive");
        Texture2D core = CrAssets.Fx("core");
        if (!additive || !core)
        {
            return;
        }

        _eyeGlow = new Material(additive) { hideFlags = HideFlags.HideAndDontSave, mainTexture = Almond() };
        _eyeGlow.SetColor("_Color", EyeColor);
        _eyeGlow.SetFloat("_Boost", 2f);
        _eyeRoot = new GameObject("CrEyes").transform;
        _eyeRoot.SetParent(_helmet.transform.parent, false);
        _eyeRoot.gameObject.layer = _helmet.layer;
        foreach (string name in new[] { "EyeL", "EyeR" })
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            Object.Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(_eyeRoot, false);
            quad.layer = _helmet.layer;
            var renderer = quad.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _eyeGlow;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _eyes.Add(quad.transform);
        }

        _eyeLight = AddLight(_helmet.transform, new Color(0.6f, 0.85f, 1f), 1.6f, 2.5f);
        _eyeLight.transform.localPosition = (EyeLeft + EyeRight) * 0.5f;
    }

    private static Texture2D Almond()
    {
        if (_almond)
        {
            return _almond;
        }

        _almond = Bake(128, 64, (u, v) =>
        {
            float x = (u - 0.5f) * 2f;
            float y = (v - 0.5f) * 2f;
            float lid = 0.42f * Mathf.Pow(Mathf.Clamp01(1f - x * x), 0.75f);
            float body = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(1f - Mathf.Abs(y) / Mathf.Max(0.001f, lid)) * 1.8f) * Mathf.Clamp01((0.92f - Mathf.Abs(x)) * 6f);
            float core = Mathf.Exp(-(x * x * 5f + y * y * 40f));
            float halo = 0.4f * Mathf.Exp(-(x * x * 2f + y * y * 6f)) * (1f - x * x) * (1f - y * y);
            return Mathf.Clamp01(body * 0.7f + core * 0.6f + halo);
        });
        return _almond;
    }

    private static Texture2D Bake(int width, int height, Func<float, float, float> shade)
    {
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset,
            name = "CrEyeFx"
        };
        var pixels = new Color[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float value = shade((x + 0.5f) / width, (y + 0.5f) / height);
                pixels[y * width + x] = new Color(value, value, value, value);
            }
        }

        texture.SetPixels(pixels);
        texture.Apply();
        return texture;
    }

    private static Light AddLight(Transform parent, Color color, float intensity, float range)
    {
        var holder = new GameObject("CrLight");
        holder.transform.SetParent(parent, false);
        Light light = holder.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.intensity = intensity;
        light.range = range;
        light.shadows = LightShadows.None;
        return light;
    }

    private static Transform Tip(Transform sword)
    {
        var tip = new GameObject("Tip").transform;
        Transform model = sword.Find("Model") ?? sword;
        tip.SetParent(model, false);
        tip.localPosition = Vector3.up * 0.95f;
        var bottom = new GameObject("Base").transform;
        bottom.SetParent(model, false);
        bottom.localPosition = Vector3.up * 0.25f;
        tip.SetParent(bottom, true);
        return tip;
    }

    private void Hats(PlayerNetworkController avatar)
    {
        Transform model = avatar.transform.Find("PLAYER_MODEL");
        if (!model)
        {
            return;
        }

        foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer.enabled && renderer.name.ToLowerInvariant().Contains("hat") && !(_helmet && renderer.transform.IsChildOf(_helmet.transform)))
            {
                renderer.enabled = false;
                _hats.Add(renderer);
            }
        }
    }

    private static float Average(Vector3 scale) => (Mathf.Abs(scale.x) + Mathf.Abs(scale.y) + Mathf.Abs(scale.z)) / 3f;

    private static Transform ThirdPersonKatana(Transform root)
    {
        Transform holder = Node(root, "ThirdPersonWeapons");
        return holder ? holder.Find("Katana") : null;
    }

    private static Renderer Mesh(Transform root)
    {
        Transform model = Node(root, "headmesh");
        return model ? model.GetComponent<Renderer>() : null;
    }

    private static Transform Node(Transform root, string name)
    {
        foreach (Transform node in root.GetComponentsInChildren<Transform>(true))
        {
            if (node.name == name)
            {
                return node;
            }
        }

        return null;
    }

    private static void Layer(GameObject root, int layer)
    {
        foreach (Transform node in root.GetComponentsInChildren<Transform>(true))
        {
            node.gameObject.layer = layer;
        }
    }
}
