using UnityEngine;

public class LeaderboardButton : MonoBehaviour
{
	public void OpenLeaderboardDialog()
	{
		if (leaderboardDialogPrefab == null)
		{
			return;
		}
		if (leaderboardDialog == null)
		{
			GameObject gameObject = UnityEngine.Object.Instantiate<GameObject>(leaderboardDialogPrefab, 15f * Vector3.back + Vector3.down, Quaternion.identity);
			leaderboardDialog = gameObject.GetComponent<LeaderboardDialog>();
		}
		leaderboardDialog.Open();
	}

	[SerializeField]
	private GameObject leaderboardDialogPrefab;

	private LeaderboardDialog leaderboardDialog;
}
