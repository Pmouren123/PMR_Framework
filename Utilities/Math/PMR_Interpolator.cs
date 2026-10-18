using System;
using UnityEngine;

namespace PMR
{
    /// <summary>插值模式</summary>
    public enum InterpolationMode
    {
        /// <summary>直接设置位置, 无平滑</summary>
        None,
        /// <summary>线性插值: 平滑追向目标位置</summary>
        Linear,
        /// <summary>弹性插值: 阻尼运动, 近快远慢</summary>
        Spring
    }

    /// <summary>通用插值器: 位置 + 旋转平滑</summary>
    [Serializable]
    public class PMR_Interpolator
    {
        [Header("插值模式")]
        [SerializeField] private InterpolationMode mode = InterpolationMode.Linear;

        [Header("线性参数")]
        [Tooltip("每秒逼近速度 (值越大越跟手)")]
        [SerializeField] private float linearSpeed = 15f;

        [Header("弹性参数")]
        [Tooltip("阻尼系数 (0=无阻尼, 1=超临界阻尼)")]
        [SerializeField] private float springDamping = 0.7f;

        [Tooltip("刚度 (值越大弹性越强)")]
        [SerializeField] private float springStiffness = 30f;

        private Vector3 targetPosition;
        private Quaternion targetRotation = Quaternion.identity;
        private Vector3 velocity;
        private Vector3 currentPosition;
        private Quaternion currentRotation = Quaternion.identity;
        private bool hasTarget;
        private bool hasPosition;
        private bool hasRotation;

        public InterpolationMode Mode
        {
            get => mode;
            set => mode = value;
        }

        public float LinearSpeed
        {
            get => linearSpeed;
            set => linearSpeed = Mathf.Max(0.1f, value);
        }

        /// <summary>设置目标位置</summary>
        public void SetPosition(Vector3 position)
        {
            targetPosition = position;
            hasPosition = true;
            if (!hasTarget)
            {
                currentPosition = position;
                velocity = Vector3.zero;
            }
            hasTarget = true;
        }

        /// <summary>设置目标旋转</summary>
        public void SetRotation(Quaternion rotation)
        {
            targetRotation = rotation;
            hasRotation = true;
            if (!hasTarget)
                currentRotation = rotation;
            hasTarget = true;
        }

        /// <summary>同时设置位置和旋转</summary>
        public void SetTransform(Vector3 position, Quaternion rotation)
        {
            SetPosition(position);
            SetRotation(rotation);
        }

        /// <summary>强制跳转到目标 (跳过插值)</summary>
        public void Snap()
        {
            currentPosition = targetPosition;
            currentRotation = targetRotation;
            velocity = Vector3.zero;
            hasTarget = false;
        }

        /// <summary>每帧更新, 返回当前插值结果</summary>
        public (Vector3 position, Quaternion rotation) Update(float deltaTime)
        {
            if (!hasTarget)
                return (currentPosition, currentRotation);

            switch (mode)
            {
                case InterpolationMode.Linear:
                    UpdateLinear(deltaTime);
                    break;
                case InterpolationMode.Spring:
                    UpdateSpring(deltaTime);
                    break;
            }

            return (currentPosition, currentRotation);
        }

        /// <summary>应用插值结果到 Transform</summary>
        public void Apply(Transform transform, float deltaTime)
        {
            var (pos, rot) = Update(deltaTime);
            transform.SetPositionAndRotation(pos, rot);
        }

        private void UpdateLinear(float deltaTime)
        {
            float t = 1f - Mathf.Exp(-linearSpeed * deltaTime);

            if (hasPosition)
                currentPosition = Vector3.Lerp(currentPosition, targetPosition, t);

            if (hasRotation)
                currentRotation = Quaternion.Slerp(currentRotation, targetRotation, t);
        }

        private void UpdateSpring(float deltaTime)
        {
            if (hasPosition)
            {
                // 临界阻尼弹簧
                float k = springStiffness;
                float d = 2f * springDamping * Mathf.Sqrt(k);

                Vector3 displacement = currentPosition - targetPosition;
                Vector3 acceleration = -k * displacement - d * velocity;
                velocity += acceleration * deltaTime;
                currentPosition += velocity * deltaTime;
            }

            if (hasRotation)
                currentRotation = Quaternion.Slerp(currentRotation, targetRotation, 1f - Mathf.Exp(-linearSpeed * 0.5f * deltaTime));
        }

        /// <summary>重置所有状态</summary>
        public void Reset()
        {
            hasTarget = false;
            hasPosition = false;
            hasRotation = false;
            velocity = Vector3.zero;
        }
    }
}
