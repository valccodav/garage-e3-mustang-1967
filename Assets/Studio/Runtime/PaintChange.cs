using System.Linq;
using UnityEngine;

namespace Studio
{
    /// <summary>
    /// Changes the paint of a car while the visitor looks. Sweep: the new colour comes in along the body over a front some metres wide, and there is no
    /// edge to see. Cut: the colour changes at once, and a fine dust of the old one leaves the body. Works on any car that wears Car/CarPaint; both
    /// paints are taken from their materials. Tools > Studio > Paint change for the car on the platform gives it to a car, with its dust.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PaintChange : MonoBehaviour
    {
        public enum Way { Sweep, Cut }

        [SerializeField, Tooltip("What Next paint goes through, one after another.")] Material[] _paints = new Material[0];
        [SerializeField, Tooltip("How the colour changes when the caller does not say.")] Way _way = Way.Sweep;
        [SerializeField, Range(.5f, 8f), Tooltip("Seconds a sweep takes.")] float _seconds = 3f;
        [SerializeField, Range(.2f, 6f), Tooltip("Metres from the old colour to the new one: the wider, the calmer.")] float _softness = 3f;
        [SerializeField, Tooltip("The specks that leave the body at a cut; how they look is set in their material.")] MeshRenderer _dust;

        public const string ShaderName = "Car/CarPaint";
        const string FlakesOn = "_FLAKES";
        static readonly int Colour = Shader.PropertyToID("_BaseColor"), FlakeColour = Shader.PropertyToID("_FlakeColor"), Flakes = Shader.PropertyToID("_Flakes"), FlakeSize = Shader.PropertyToID("_FlakeSize"),
            Second = Shader.PropertyToID("_Second"), SecondColour = Shader.PropertyToID("_SecondColor"),
            NextColour = Shader.PropertyToID("_NextColor"), NextFlakeColour = Shader.PropertyToID("_NextFlakeColor"), NextFlakes = Shader.PropertyToID("_NextFlakes"),
            Front = Shader.PropertyToID("_ChangeFront"), Softness = Shader.PropertyToID("_ChangeSoft"), DustColour = Shader.PropertyToID("_Colour"), DustAge = Shader.PropertyToID("_Age"), DustLife = Shader.PropertyToID("_Life");

        Material _worn, _old, _new;            // the car's own copy of its paint, and what it changes from and to
        Material _paint;                       // the project's paint it wears or is about to wear
        MaterialPropertyBlock _specks;
        Bounds _body;                          // the painted parts, in the car's own space
        float _time, _dustTime;
        bool _sweeping;
        int _at;

        public bool Changing => _sweeping || (_dust != null && _dust.enabled);
        public Material[] Paints => _paints;

        /// <summary>For the editor's tool: the paints to go through and the dust.</summary>
        public void Set(Material[] paints, MeshRenderer dust) { _paints = paints; _dust = dust; }

        /// <summary>Starts to change the paint, in the way that is set in the inspector.</summary>
        public void Wear(Material paint) => Wear(paint, _way);

        public void Wear(Material paint, Way way)
        {
            if (paint == null || !Dress() || paint == _paint) return;
            if (_sweeping) Finish();
            _paint = paint;
            if (way == Way.Cut) { Puff(); _worn.CopyPropertiesFromMaterial(paint); return; }

            _old.CopyPropertiesFromMaterial(_worn);
            _new.CopyPropertiesFromMaterial(paint);
            // flakes and the second colour grow out of nothing and go into nothing: a paint without them has none, of the other paint's kind
            var before = _old.IsKeywordEnabled(FlakesOn); var after = _new.IsKeywordEnabled(FlakesOn);
            if (!before) { _old.SetFloat(Flakes, 0f); _old.SetFloat(FlakeSize, _new.GetFloat(FlakeSize)); _old.SetColor(FlakeColour, _new.GetColor(FlakeColour)); }
            if (!after) { _new.SetFloat(Flakes, 0f); _new.SetFloat(FlakeSize, _old.GetFloat(FlakeSize)); _new.SetColor(FlakeColour, _old.GetColor(FlakeColour)); }
            if (_old.GetFloat(Second) == 0f) _old.SetColor(SecondColour, _new.GetColor(SecondColour));
            if (_new.GetFloat(Second) == 0f) _new.SetColor(SecondColour, _old.GetColor(SecondColour));
            _worn.SetFloat(Flakes, _old.GetFloat(Flakes)); _worn.SetColor(FlakeColour, _old.GetColor(FlakeColour));
            if (before || after) _worn.EnableKeyword(FlakesOn);
            _worn.SetColor(NextColour, _new.GetColor(Colour));
            _worn.SetColor(NextFlakeColour, _new.GetColor(FlakeColour));
            _worn.SetFloat(NextFlakes, _new.GetFloat(Flakes));
            _time = 0f; _sweeping = true;
            Sweep();
        }

        [ContextMenu("Next paint, a soft sweep")] void NextSwept() => Next(Way.Sweep);
        [ContextMenu("Next paint, a cut with dust")] void NextCut() => Next(Way.Cut);
        public void Next(Way way) { if (Application.isPlaying && _paints.Length > 0) Wear(_paints[_at = (_at + 1) % _paints.Length], way); }

        void LateUpdate()
        {
            if (_sweeping)
            {
                _time += Time.deltaTime;
                if (_time >= _seconds) Finish(); else Sweep();
            }
            if (_dust != null && _dust.enabled)
            {
                _dustTime += Time.deltaTime;
                if (_dustTime > _dust.sharedMaterial.GetFloat(DustLife) + .3f) _dust.enabled = false; else Dust();
            }
        }

        void Sweep()
        {
            var t = Mathf.SmoothStep(0f, 1f, _time / _seconds);
            // the rest drifts over the whole car, so that nothing jumps at the end
            foreach (var number in Numbers) _worn.SetFloat(number, Mathf.Lerp(_old.GetFloat(number), _new.GetFloat(number), t));
            _worn.SetColor(SecondColour, Color.Lerp(_old.GetColor(SecondColour), _new.GetColor(SecondColour), t));
            // the front starts ahead of the nose and ends behind the tail
            var z = Mathf.Lerp(_body.max.z + _softness * .5f, _body.min.z - _softness * .5f, t);
            var plane = new Plane(-transform.forward, transform.TransformPoint(new Vector3(0f, 0f, z)));
            _worn.SetVector(Front, new Vector4(plane.normal.x, plane.normal.y, plane.normal.z, plane.distance));
            _worn.SetFloat(Softness, _softness);
        }

        static readonly int[] Numbers = new[] { "_Metallic", "_Smoothness", "_CoatMask", "_EdgeDepth", "_EdgeWidth", "_Second", "_FlakeSize", "_Peel", "_PeelSize" }.Select(Shader.PropertyToID).ToArray();

        void Finish()
        {
            _worn.CopyPropertiesFromMaterial(_paint);
            _worn.SetFloat(Softness, 0f);
            _sweeping = false;
        }

        void Puff()
        {
            if (_dust == null) return;
            _specks ??= new MaterialPropertyBlock();
            // the dust has the hue of the old paint, but it is lit from all around: a dark paint gives a light dust as well
            var hue = _worn.GetColor(Colour);
            _specks.SetColor(DustColour, Color.Lerp(hue * (.8f / Mathf.Max(hue.maxColorComponent, .02f)), Color.white, .15f));
            _dustTime = 0f; _dust.enabled = true;
            Dust();
        }

        void Dust() { _specks.SetFloat(DustAge, _dustTime); _dust.SetPropertyBlock(_specks); }

        /// <summary>The painted parts get one copy of their paint, so that the material in the project stays as it is.</summary>
        bool Dress()
        {
            if (_worn != null) return true;
            var parts = GetComponentsInChildren<MeshRenderer>(true).Where(p => p.sharedMaterials.Any(IsPaint)).ToArray();
            if (parts.Length == 0) return false;
            _paint = parts[0].sharedMaterials.First(IsPaint);
            _worn = new Material(_paint) { name = "Paint worn" }; _old = new Material(_worn); _new = new Material(_worn);
            for (var n = 0; n < parts.Length; n++)
            {
                parts[n].sharedMaterials = parts[n].sharedMaterials.Select(m => IsPaint(m) ? _worn : m).ToArray();
                var box = parts[n].localBounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = box.center + Vector3.Scale(box.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                    var p = transform.InverseTransformPoint(parts[n].transform.TransformPoint(corner));
                    if (n == 0 && i == 0) _body = new Bounds(p, Vector3.zero); else _body.Encapsulate(p);
                }
            }
            return true;
        }

        public static bool IsPaint(Material m) => m != null && m.shader.name == ShaderName;

        void OnDestroy()
        {
            Destroy(_worn); Destroy(_old); Destroy(_new);
        }
    }
}
