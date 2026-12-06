using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class PowerupButton : MonoBehaviour
	{
		private void Start()
		{
			Initialize();
		}

		private void Initialize()
		{
			if (initialized)
			{
				return;
			}
			textMeshes = GetComponentsInChildren<TextMeshPro>();
			initialized = true;
		}

		public void SetText(string text)
		{
			Initialize();
			for (int i = 0; i < textMeshes.Length; i++)
			{
				textMeshes[i].text = text;
			}
		}

		public void SetAvailable(bool available)
		{
			disabledIcon.SetActive(!available);
		}

		public void SetUsedState(bool used)
		{
			spriteAnimation.Play((!used) ? "Default" : "Used");
		}

		[SerializeField]
		private GameObject disabledIcon;

		[SerializeField]
		private SpriteAnimation spriteAnimation;

		private TextMeshPro[] textMeshes;

		private bool initialized;
	}
}
