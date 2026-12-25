using System;
using UnityEngine;

namespace Studio
{
    /// <summary>Turns the platform's plate and the car on it together. Set the angle to look at the car from another side; give a speed to let it turn in Play mode.</summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class Turntable : MonoBehaviour
    {
        [SerializeField, Range(-180f, 180f), Tooltip("Where the platform stands, in degrees.")] float _angle;
        [SerializeField, Tooltip("Degrees a second in Play mode; 0 keeps it still.")] float _speed;
        [SerializeField, Tooltip("The garage's plate, P_Deck. The rim around it stays.")] Transform _plate;
        [SerializeField, HideInInspector] Quaternion _plateAtRest = Quaternion.identity;

        /// <summary>The platform has moved to another angle.</summary>
        public event Action Turned;

        public float Angle
        {
            get => _angle;
            set { _angle = Mathf.Repeat(value + 180f, 360f) - 180f; Apply(); }
        }

        /// <summary>Takes the plate of another garage, as it stands now.</summary>
        public void SetPlate(Transform plate)
        {
            _plate = plate;
            _plateAtRest = plate.rotation;
            Apply();
        }

        void OnValidate() => Apply();

        void Update()
        {
            if (Application.isPlaying && _speed != 0f) Angle += _speed * Time.deltaTime;
        }

        void Apply()
        {
            var turn = Quaternion.AngleAxis(_angle, Vector3.up);
            transform.rotation = turn;
            if (_plate != null) _plate.rotation = turn * _plateAtRest;
            Turned?.Invoke();
        }
    }
}
