using UnityEngine;

public class StarCountInfo : MonoBehaviour, IShowButtonReceiver
{
	public void OnShowButton(GameObject sender)
	{
		if (label == null)
		{
			label = base.transform.GetComponentInChildren<TextMesh>();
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

	private TextMesh label;
}
