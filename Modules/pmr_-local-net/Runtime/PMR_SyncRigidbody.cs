using UnityEngine;

namespace PMR
{
    /// <summary>
    /// 3D物理同步: 扩展PMR_NetMonoBehaviour, 同步velocity+angularVelocity, 定时position校准
    /// 挂载到带Rigidbody的物体上, LocalUpdate发送物理状态, RemoteUpdate接收并应用
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class PMR_SyncRigidbody : PMR_NetMonoBehaviour
    {
        [System.Serializable]
        public class SyncBody
        {
            public Vector3 velocity;
            public Vector3 angularVelocity;
            public Vector3 position;
            public Quaternion rotation;
        }

        private Rigidbody _rb;
        private SyncBody _state = new SyncBody();
        private float _calibrateTimer;
        private bool _wasSleeping;

        // 写入阈值(最小值过滤噪音)
        private const float VelThreshold = 0.001f;
        // position校准间隔(秒)
        private const float CalibrateInterval = 1f;
        // 校准插值强度
        private const float CalibrateStrength = 0.3f;

        protected override void LocalAwake()
        {
            _rb = GetComponent<Rigidbody>();
        }

        protected override void RemoteAwake()
        {
            _rb = GetComponent<Rigidbody>();
            if (_rb != null)
                _rb.isKinematic = true;
        }

        protected override void LocalFixedUpdate()
        {
            if (_rb == null) return;
            if (_rb.IsSleeping()) return;

            _state.velocity = GetLinearVelocity(_rb);
            _state.angularVelocity = _rb.angularVelocity;

            _calibrateTimer += Time.fixedDeltaTime;
            if (_calibrateTimer >= CalibrateInterval)
            {
                _calibrateTimer = 0f;
                _state.position = transform.position;
                _state.rotation = transform.rotation;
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
                || _state.angularVelocity.sqrMagnitude > VelThreshold * VelThreshold;
        }

        internal SyncBody GetPhysicsState() => _state;

        internal void ApplyPhysicsState(SyncBody remoteState)
        {
            if (_rb == null) return;

            SetLinearVelocity(_rb, remoteState.velocity);
            _rb.angularVelocity = remoteState.angularVelocity;

            if (remoteState.position != Vector3.zero)
            {
                transform.position = Vector3.Lerp(transform.position, remoteState.position, CalibrateStrength);
                transform.rotation = Quaternion.Slerp(transform.rotation, remoteState.rotation, CalibrateStrength);
            }
        }

        private static Vector3 GetLinearVelocity(Rigidbody rb)
        {
#if UNITY_6000_0_OR_NEWER
            return rb.linearVelocity;
#else
            return rb.velocity;
#endif
        }

        private static void SetLinearVelocity(Rigidbody rb, Vector3 velocity)
        {
#if UNITY_6000_0_OR_NEWER
            rb.linearVelocity = velocity;
#else
            rb.velocity = velocity;
#endif
        }
    }
}
