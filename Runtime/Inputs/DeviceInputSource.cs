using UnityEngine;

namespace Universal3C.Inputs
{
    /// <summary>
    /// 旧 Input Manager 适配器，Both 模式也走此路径。默认使用标准轴和左 Shift。
    /// 项目专用的手柄轴和冲刺键可选。仅启用新输入系统的项目请提供自己的 InputSource。
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Universal3C/Inputs/DeviceInputSource")]
    public class DeviceInputSource : InputSource
    {
        [Tooltip("可选的 Input Manager 冲刺按钮名。留空时使用左 Shift。")]
        [SerializeField] private string sprintButton = "";
        [Tooltip("可选的手柄视角水平轴名，留空时不读取。")]
        [SerializeField] private string lookXAxis = "";
        [Tooltip("可选的手柄视角竖直轴名，留空时不读取。")]
        [SerializeField] private string lookYAxis = "";
        [Tooltip("点击游戏画面时重新锁定鼠标。")]
        [SerializeField] private bool lockCursorOnClick = true;

#if !ENABLE_LEGACY_INPUT_MANAGER && ENABLE_INPUT_SYSTEM
        private bool _warned;   // "新 Input System 还没写"只提示一次
#endif

        private void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (lockCursorOnClick && GameplayInput.Enabled && Cursor.lockState != CursorLockMode.Locked && Input.GetMouseButtonDown(0))
                GameplayInput.SetEnabled(true);
#endif
        }

        public override InputFrame Read()
        {
            if (!Application.isPlaying || !GameplayInput.Enabled)
                return default;
#if ENABLE_LEGACY_INPUT_MANAGER
            bool mouseLocked = Cursor.lockState == CursorLockMode.Locked;
            return new InputFrame
            {
                Move = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")),
                JumpPressed = Input.GetButtonDown("Jump"),
                SprintHeld = string.IsNullOrEmpty(sprintButton) ? Input.GetKey(KeyCode.LeftShift) : Input.GetButton(sprintButton),
                Look = new Vector2(string.IsNullOrEmpty(lookXAxis) ? 0f : Input.GetAxisRaw(lookXAxis),
                                   string.IsNullOrEmpty(lookYAxis) ? 0f : Input.GetAxisRaw(lookYAxis)),
                LookDelta = mouseLocked ? new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) : Vector2.zero,
                Zoom = Input.mouseScrollDelta.y,
            };
#elif ENABLE_INPUT_SYSTEM
            if (!_warned)
            {
                Debug.LogWarning("DeviceInputSource 需要旧 Input Manager。仅启用新输入系统时请提供自定义 InputSource。", this);
                _warned = true;
            }
            return default;
#else
            return default;
#endif
        }
    }
}
