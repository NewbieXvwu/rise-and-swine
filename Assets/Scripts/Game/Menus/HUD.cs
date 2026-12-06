using RiseAndSwine.Core;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class HUD : WPFMonoBehaviour
	{
		private void Start()
		{
			if (WPFMonoBehaviour.gameData.m_blueprintPrefab)
			{
				Transform transform = Instantiate<Transform>(WPFMonoBehaviour.gameData.m_blueprintPrefab, WPFMonoBehaviour.levelManager.StartingPosition, Quaternion.identity);
				transform.name = "BlueprintUI";
				transform.parent = WPFMonoBehaviour.levelManager.transform;
				if (WPFMonoBehaviour.levelManager.m_blueprintTexture)
				{
					GUITextureAspectFix blueprint = transform.GetComponent<GUITextureAspectFix>();
					if (blueprint == null)
						blueprint = transform.gameObject.AddComponent<GUITextureAspectFix>();
					blueprint.Texture = WPFMonoBehaviour.levelManager.m_blueprintTexture;
				}
			}
		}
	}
}
