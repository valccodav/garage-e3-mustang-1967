using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Studio
{
    /// <summary>
    /// The lamps keep their shadow maps while nothing moves, so a still scene pays nothing for them. When the platform turns, the maps are drawn
    /// again every frame, all of them or as many as the setting allows, one lamp after another.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class LampShadows : MonoBehaviour
    {
        [SerializeField, Tooltip("Whose turning moves the shadows; found by itself when left empty.")] Turntable _turntable;
        [SerializeField, Range(1, 64), Tooltip("Shadow maps drawn again in one frame while the platform turns. With fewer than there are lamps it is a little cheaper, but a shadow that comes late flickers on the body.")] int _mapsPerFrame = 32;

        readonly List<HDAdditionalLightData> _lamps = new List<HDAdditionalLightData>();
        int _next, _left;

        /// <summary>Follows another platform.</summary>
        public void Watch(Turntable turntable) { OnDisable(); _turntable = turntable; OnEnable(); }

        /// <summary>Draws every lamp's shadow map again. Call it when something but the platform has moved.</summary>
        public void Refresh() => _left = _lamps.Count;

        void OnEnable()
        {
            if (_turntable == null) _turntable = FindAnyObjectByType<Turntable>();
            _lamps.Clear();
            Take(this); if (_turntable != null) Take(_turntable);
            if (_turntable != null) _turntable.Turned += Refresh;
            Refresh();
        }

        /// <summary>The lamps under an object: the hall's own, and those of the car on the platform, its headlights.</summary>
        void Take(Component from)
        {
            foreach (var lamp in from.GetComponentsInChildren<HDAdditionalLightData>(true))      // also those that are switched on later
                if (lamp.shadowUpdateMode == ShadowUpdateMode.OnDemand && lamp.GetComponent<Light>().shadows != LightShadows.None) _lamps.Add(lamp);
        }

        void OnDisable()
        {
            if (_turntable != null) _turntable.Turned -= Refresh;
        }

        void LateUpdate()
        {
            if (!Application.isPlaying) Refresh();      // in the editor anything may have been moved by hand
            for (var i = Mathf.Min(_left, Application.isPlaying ? _mapsPerFrame : _lamps.Count); i > 0; i--, _left--)
            {
                var lamp = _lamps[_next = (_next + 1) % _lamps.Count];
                if (lamp != null && lamp.isActiveAndEnabled) lamp.RequestShadowMapRendering();
            }
        }
    }
}
