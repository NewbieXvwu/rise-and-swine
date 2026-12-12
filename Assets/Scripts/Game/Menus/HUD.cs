using RiseAndSwine.Core;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class HUD : WPFMonoBehaviour
	{
		private void Start()
		{
			if (GameData.Current.m_blueprintPrefab)
			{
				Transform transform = Instantiate<Transform>(GameData.Current.m_blueprintPrefab, SceneObjects.LevelManager.StartingPosition, Quaternion.identity);
				transform.name = "BlueprintUI";
				transform.parent = SceneObjects.LevelManager.transform;
				if (SceneObjects.LevelManager.BlueprintTexture)
				{
					GUITextureAspectFix blueprint = transform.GetComponent<GUITextureAspectFix>();
					if (blueprint == null)
						blueprint = transform.gameObject.AddComponent<GUITextureAspectFix>();
					blueprint.Texture = SceneObjects.LevelManager.BlueprintTexture;
				}
			}
		}
	}
}
