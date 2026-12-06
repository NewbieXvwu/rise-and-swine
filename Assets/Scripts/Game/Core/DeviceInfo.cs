using UnityEngine;

namespace RiseAndSwine.Core
{
	public class DeviceInfo
	{
		public static bool UsesTouchInput
		{
			get
			{
				return Singleton<InputManager>.Instance.UsesTouchInput;
			}
		}

		public static bool IsDesktop
		{
			get
			{
				RuntimePlatform runtimePlatform = Application.platform;
				return runtimePlatform == RuntimePlatform.OSXEditor || runtimePlatform == RuntimePlatform.OSXPlayer || runtimePlatform == RuntimePlatform.WindowsPlayer || runtimePlatform == RuntimePlatform.WindowsEditor || runtimePlatform == RuntimePlatform.LinuxPlayer || runtimePlatform == RuntimePlatform.LinuxEditor;
			}
		}
	}
}
