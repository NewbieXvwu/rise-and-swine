using RiseAndSwine.Messages;
using RiseAndSwine.Saves;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class StarCountInfo : MonoBehaviour, IShowButtonReceiver
	{
		public void OnShowButton(GameObject sender)
		{
			if (label == null)
			{
				label = transform.GetComponentInChildren<TextMeshPro>();
			}
			UpdateCount();
		}

		public void UpdateCount()
		{
			if (label == null)
			{
				return;
			}
			int num = 0;
			if (GameProgress.Initialized)
			{
				num = GameProgress.GetAllStars();
			}
			label.text = string.Format("{0}", num);
		}

		private TextMeshPro label;
	}
}
