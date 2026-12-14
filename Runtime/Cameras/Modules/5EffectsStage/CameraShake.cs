using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>
    /// 震动：调用 Shake() 以后，镜头的朝向抖一下，随时间线性衰减。挂在调度者上（混合之后）。
    /// 用 Perlin 噪声给 pitch / yaw / roll 加偏移，只改这一帧的输出，不影响玩家控制的 yaw / pitch。
    /// 自己不决定什么时候震：由外面调用（比如切换 Rig 时按过渡里配的震动）
    /// </summary>
    [AddComponentMenu("Universal3C/Cameras/5 EffectsStage/CameraShake")]
    public class CameraShake : OptionalCameraModule
    {
        // 最短的震动时长（秒）：衰减时要除以时长，传 0 进来也不会除以 0
        private const float MinDuration = 0.001f;

        [Tooltip("抖动的频率（次/秒）")]
        [SerializeField] private float frequency = 20f;

        public override CameraStage Stage => CameraStage.Effects;

        private float _amplitude;
        private float _duration;
        private float _time;

        /// <summary>震一下：amplitude 度，duration 秒衰减完。比正在震的弱就忽略</summary>
        public void Shake(float amplitude, float duration)
        {
            float remaining = _duration > 0f ? _amplitude * Mathf.Clamp01(1f - _time / _duration) : 0f;
            if (amplitude < remaining)
                return;
            _amplitude = amplitude;
            _duration = Mathf.Max(duration, MinDuration);
            _time = 0f;
        }

        public override void Process(CameraDirector director, ref CameraPose pose)
        {
            if (_duration <= 0f)
                return;
            _time += director.DeltaTime;
            float k = Mathf.Clamp01(1f - _time / _duration);
            if (k <= 0f)
            {
                _duration = 0f;
                return;
            }
            float a = _amplitude * k;
            float t = Time.time * frequency;
            var euler = new Vector3(
                (Mathf.PerlinNoise(t, 0.1f) - 0.5f) * 2f * a,
                (Mathf.PerlinNoise(t, 3.7f) - 0.5f) * 2f * a,
                (Mathf.PerlinNoise(t, 7.3f) - 0.5f) * 2f * a * 0.5f);
            pose.Rotation *= Quaternion.Euler(euler);
        }

        public override void ResetState() => _duration = 0f;
    }
}
