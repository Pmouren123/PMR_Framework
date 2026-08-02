using UnityEngine;

namespace PMR
{
    /// <summary>
    /// 2D物理同步: 扩展PMR_NetMonoBehaviour, 同步velocity+angularVelocity, 定时position校准
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class PMR_SyncRigidbody2D : PMR_NetMonoBehaviour
    {
        [System.Serializable]
        public class SyncBody2D
        {
            public Vector2 velocity;
            public float angularVelocity;
            public Vector3 position;
            public float rotation;
        }

        private Rigidbody2D _rb;
        private SyncBody2D _state = new SyncBody2D();
        private float _calibrateTimer;
        private bool _wasSleeping;

        private const float VelThreshold = 0.001f;
        private const float CalibrateInterval = 1f;
        private const float CalibrateStrength = 0.3f;

        protected override void LocalAwake()
        {
            _rb = GetComponent<Rigidbody2D>();
        }

        protected override void RemoteAwake()
        {
            _rb = GetComponent<Rigidbody2D>();
            if (_rb != null)
                _rb.bodyType = RigidbodyType2D.Kinematic;
        }

        protected override void LocalFixedUpdate()
        {
            if (_rb == null) return;
            if (_rb.IsSleeping()) return;

            _state.velocity = _rb.linearVelocity;
            _state.angularVelocity = _rb.angularVelocity;

            _calibrateTimer += Time.fixedDeltaTime;
            if (_calibrateTimer >= CalibrateInterval)
            {
                _calibrateTimer = 0f;
                _state.position = transform.position;
                _state.rotation = transform.rotation.eulerAngles.z;
            }
        }

        internal bool HasDirtyPhysics()
        {
            if (_rb == null) return false;
            if (_rb.IsSleeping())
            {
                if (!_wasSleeping) return false;
                _wasSleeping = true;
                return false;
            }
            _wasSleeping = false;

            return _state.velocity.sqrMagnitude > VelThreshold * VelThreshold
                || Mathf.Abs(_state.angularVelocity) > VelThreshold;
        }

        internal SyncBody2D GetPhysicsState() => _state;

        internal void ApplyPhysicsState(SyncBody2D remoteState)
        {
            if (_rb == null) return;

            _rb.linearVelocity = remoteState.velocity;
            _rb.angularVelocity = remoteState.angularVelocity;

            if (remoteState.position != Vector3.zero)
            {
                transform.position = Vector3.Lerp(transform.position, remoteState.position, CalibrateStrength);
                transform.rotation = Quaternion.Lerp(transform.rotation,
                    Quaternion.Euler(0, 0, remoteState.rotation), CalibrateStrength);
            }
        }
    }
}
