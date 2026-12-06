using RiseAndSwine.Audio;
using RiseAndSwine.Core;

namespace RiseAndSwine.Ui
{
	public class InactiveButton : WPFMonoBehaviour
	{
		private void Awake()
		{
			cachedButton = GetComponent<Button>();
			if (cachedButton != null)
			{
				InactiveButton.SetAnimate(cachedButton, false);
				cachedButton.SetInputDelegate(new Button.InputDelegate(InputHandler));
			}
		}

		private void OnDestroy()
		{
			if (cachedButton != null)
			{
				InactiveButton.SetAnimate(cachedButton, true);
				cachedButton.RemoveInputDelegate(new Button.InputDelegate(InputHandler));
			}
		}

		private void InputHandler(InputEvent input)
		{
			if (input.type == InputEvent.EventType.Press)
			{
				Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.inactiveButton);
			}
		}

		public static void SetAnimate(Button target, bool state)
		{
			target.SetAnimate(state);
		}

		private Button cachedButton;
	}
}
