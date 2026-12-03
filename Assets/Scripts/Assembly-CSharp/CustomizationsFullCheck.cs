using UnityEngine;

public class CustomizationsFullCheck : WPFMonoBehaviour
{
	public bool AllCommon
	{
		get
		{
			return CustomizationManager.CustomizationCount(BasePart.PartTier.Common, CustomizationManager.PartFlags.Locked | CustomizationManager.PartFlags.Craftable) <= 0;
		}
	}

	public bool AllRare
	{
		get
		{
			return CustomizationManager.CustomizationCount(BasePart.PartTier.Rare, CustomizationManager.PartFlags.Locked | CustomizationManager.PartFlags.Craftable) <= 0;
		}
	}

	public bool AllEpic
	{
		get
		{
			return CustomizationManager.CustomizationCount(BasePart.PartTier.Epic, CustomizationManager.PartFlags.Locked | CustomizationManager.PartFlags.Craftable) <= 0;
		}
	}

	private void Awake()
	{
		Check();
	}

	public void Check()
	{
		commonTierIndicator.SetActive(AllCommon);
		rareTierIndicator.SetActive(AllRare);
		epicTierIndicator.SetActive(AllEpic);
	}

	[SerializeField]
	private GameObject commonTierIndicator;

	[SerializeField]
	private GameObject rareTierIndicator;

	[SerializeField]
	private GameObject epicTierIndicator;
}
