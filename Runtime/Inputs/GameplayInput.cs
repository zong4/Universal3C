using UnityEngine;

namespace Universal3C.Inputs
{
    /// <summary>
    /// 游戏输入的总开关。调试菜单（比如传送菜单）打开时关掉，角色和镜头就不响应键盘、鼠标、手柄。
    /// 放在最底层，移动、镜头和调试工具都能用，又不互相依赖。
    /// 开关的同时管鼠标：打开时锁住、藏起来（转镜头），关掉时解锁、显示（点菜单）
    /// </summary>
    public static class GameplayInput
    {
        public static bool Enabled { get; private set; } = true;

        public static void SetEnabled(bool enable)
        {
            Enabled = enable;
            if (enable)
                LockCursor();
            else
                ReleaseCursor();
        }

        // 锁住、藏起来：鼠标移动用来转镜头
        private static void LockCursor()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        // 解锁、显示：用来点菜单
        private static void ReleaseCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}
