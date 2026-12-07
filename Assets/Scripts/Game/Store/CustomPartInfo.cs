using System;
using System.Collections.Generic;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Store
{
	[Serializable]
	public class CustomPartInfo
	{
		public BasePart.PartType PartType
		{
			get
			{
				return partType;
			}
		}

		/// <summary>The resource ID of <see cref="PartType" />.</summary>
		public ResourceId Id
		{
			get
			{
				return LegacyPartIds.ToId(partType);
			}
		}

		public List<BasePart> PartList
		{
			get
			{
				return customParts;
			}
		}

		[SerializeField]
		private BasePart.PartType partType;

		[SerializeField]
		private List<BasePart> customParts;
	}
}
