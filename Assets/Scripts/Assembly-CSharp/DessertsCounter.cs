using UnityEngine;

public class DessertsCounter : WPFMonoBehaviour
{
	private void Start()
	{
		text = base.transform.Find("AnimationNode/DessertsCounter").GetComponent<TextMesh>();
		textShadow = base.transform.Find("AnimationNode/DessertsCounter/DessertsCounterShadow").GetComponent<TextMesh>();
		EventManager.Connect(new EventManager.OnEvent<Dessert.DessertCollectedEvent>(ReceiveDessertCollected));
	}

	private void OnEnable()
	{
		base.gameObject.SetActive(WPFMonoBehaviour.levelManager.m_sandbox && GameProgress.GetBool("ChiefPigExploded", false, GameProgress.Location.Local, null));
	}

	private void OnDestroy()
	{
		EventManager.Disconnect(new EventManager.OnEvent<Dessert.DessertCollectedEvent>(ReceiveDessertCollected));
	}

	private void ReceiveDessertCollected(Dessert.DessertCollectedEvent eventData)
	{
		playEffects = (needToUpdateCounter = true);
	}

	private void LateUpdate()
	{
		if (needToUpdateCounter)
		{
			needToUpdateCounter = false;
			text.text = WPFMonoBehaviour.levelManager.m_CollectedDessertsCount.ToString();
			textShadow.text = WPFMonoBehaviour.levelManager.m_CollectedDessertsCount.ToString();
		}
		if (playEffects)
		{
			playEffects = false;
			base.transform.Find("AnimationNode").GetComponent<Animation>().Play();
			base.transform.Find("StarburstEffect").GetComponent<ParticleSystem>().Play();
		}
	}

	private TextMesh textShadow;

	private TextMesh text;

	private bool needToUpdateCounter = true;

	private bool playEffects;
}
