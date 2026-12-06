using UnityEngine;

public class LevelStub : MonoBehaviour
{
	private void Awake()
	{
		GameObject gameObject = Singleton<GameManager>.Instance.CurrentLevelLoader().gameObject;
		Instantiate<GameObject>(gameObject);
		Destroy(base.gameObject);
	}
}
