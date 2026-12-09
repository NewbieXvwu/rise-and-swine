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
		public BasePart.PartType PartType => partType;

		/// <summary>The resource ID of <see cref="PartType" />.</summary>
		public ResourceId Id => LegacyPartIds.ToId(partType);

		public List<BasePart> PartList => customParts;

		[SerializeField]
		private BasePart.PartType partType;

		[SerializeField]
		private List<BasePart> customParts;
	}
}
