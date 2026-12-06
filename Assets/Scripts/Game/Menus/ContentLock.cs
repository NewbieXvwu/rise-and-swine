using RiseAndSwine.Levels;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class ContentLock : MonoBehaviour
	{
		public void Activate(bool forceLimit = false)
		{
			EpisodeButton component = transform.parent.GetComponent<EpisodeButton>();
			int index = component.Index;
			if (LevelInfo.IsContentLimited(index, 0) || forceLimit)
			{
				OverrideButtonAction();
			}
			else
			{
				gameObject.SetActive(false);
			}
		}

		private void OverrideButtonAction()
		{
			Button component = transform.parent.GetComponent<Button>();
			if (component != null)
			{
				component.MethodToCall.SetMethod(gameObject.GetComponent<ContentLock>(), nameof(ContentLock.ShowContentLimitNotification));
			}
		}

		public void ShowContentLimitNotification()
		{
			LevelInfo.DisplayContentLimitNotification();
		}
	}
}
