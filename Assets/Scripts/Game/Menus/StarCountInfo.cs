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
			int starCount = 0;
			if (GameProgress.Initialized)
			{
				starCount = GameProgress.GetAllStars();
			}
			label.text = $"{starCount}";
		}

		private TextMeshPro label;
	}
}
