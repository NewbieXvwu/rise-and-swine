using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Modding;
using RiseAndSwine.Saves;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class DessertsCounter : WPFMonoBehaviour
	{
		private void Start()
		{
			text = transform.Find("AnimationNode/DessertsCounter").GetComponent<TextMeshPro>();
			textShadow = transform.Find("AnimationNode/DessertsCounter/DessertsCounterShadow").GetComponent<TextMeshPro>();
			EventManager.Connect(this, new EventManager.OnEvent<Dessert.DessertCollectedEvent>(ReceiveDessertCollected));
		}

		private void OnEnable()
		{
			gameObject.SetActive(WPFMonoBehaviour.levelManager.IsSandbox && GameProgress.GetBool(ProgressKeys.ChiefPigExploded, false, GameProgress.Location.Local, null));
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
				text.text = WPFMonoBehaviour.levelManager.CollectedDessertsCount.ToString();
				textShadow.text = WPFMonoBehaviour.levelManager.CollectedDessertsCount.ToString();
			}
			if (playEffects)
			{
				playEffects = false;
				PlayAnimationNode();
				transform.Find("StarburstEffect").GetComponent<ParticleSystem>().Play();
			}
		}

		private TextMeshPro textShadow;

		private TextMeshPro text;

		private bool needToUpdateCounter = true;

		private bool playEffects;
		private void PlayAnimationNode()
		{
			Transform node = transform.Find("AnimationNode");
			// A missing node is logged below.
			AnimationPlayback playback = node ? node.GetComponent<AnimationPlayback>() : null;
			if (!node || !playback || !playback.Play())
			{
				Debug.LogError(node ? "Could not play the AnimationNode clip." : "DessertsCounter has no AnimationNode child.", this);
			}
		}

	}
}
