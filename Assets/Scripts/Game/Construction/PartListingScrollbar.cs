using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Construction
{
	public class PartListingScrollbar : MonoBehaviour
	{
		// A new-part marker sits this far in front of the part list.
		private const float NewPartMarkerDepth = 0.5f;

		private void OnEnable()
		{
			PartListing partListing = this.partListing;
			partListing.OnPartListingMoved += new Action<float>(OnPartListMoved);
			PartListing partListing2 = this.partListing;
			partListing2.OnPartListDragBegin += new Action(OnPartListDragBegin);
			PartListingScrollbutton partListingScrollbutton = scrollButton;
			partListingScrollbutton.OnDragBegin += new Action(OnButtonDragBegin);
			PartListingScrollbutton partListingScrollbutton2 = scrollButton;
			partListingScrollbutton2.OnDrag += new Action<float>(OnButtonDrag);
			PartListingScrollbutton partListingScrollbutton3 = scrollButton;
			partListingScrollbutton3.OnDragEnd += new Action(OnButtonDragEnd);
		}

		private void OnDisable()
		{
			PartListing partListing = this.partListing;
			partListing.OnPartListingMoved -= new Action<float>(OnPartListMoved);
			PartListing partListing2 = this.partListing;
			partListing2.OnPartListDragBegin -= new Action(OnPartListDragBegin);
			PartListingScrollbutton partListingScrollbutton = scrollButton;
			partListingScrollbutton.OnDragBegin -= new Action(OnButtonDragBegin);
			PartListingScrollbutton partListingScrollbutton2 = scrollButton;
			partListingScrollbutton2.OnDrag -= new Action<float>(OnButtonDrag);
			PartListingScrollbutton partListingScrollbutton3 = scrollButton;
			partListingScrollbutton3.OnDragEnd -= new Action(OnButtonDragEnd);
		}

		private void OnPartListMoved(float relativePosition)
		{
			if (waitingForListToSettle)
			{
				waitingForListToSettle = (Mathf.Abs(relativePosition - lastPartListMovement) > float.Epsilon);
				lastPartListMovement = relativePosition;
			}
			else if (!draggingButton)
			{
				float x = (relativePosition - 0.5f) * moveArea;
				scrollThumbTransform.localPosition = new Vector3(x, 0f, -1f);
			}
		}

		private void OnButtonDragBegin()
		{
			draggingButton = true;
		}

		private void OnButtonDrag(float x)
		{
			scrollThumbTransform.localPosition = new Vector3(Mathf.Clamp(x, -moveArea / 2f, moveArea / 2f), 0f, -1f);
			partListing.SetRelativePosition(Mathf.Clamp01((x + moveArea / 2f) / moveArea));
		}

		private void OnButtonDragEnd()
		{
			draggingButton = false;
			waitingForListToSettle = true;
		}

		private void OnPartListDragBegin()
		{
			waitingForListToSettle = false;
			draggingButton = false;
		}

		public GameObject SetNewPartButton(float relativePosition)
		{
			if (newPartMarkers == null)
			{
				newPartMarkers = new Dictionary<int, RiseAndSwine.Core.Tuple<GameObject, float>>();
			}
			GameObject gameObject = Instantiate<GameObject>(newPartMarkerPrefab);
			gameObject.transform.parent = transform;
			gameObject.transform.localPosition = new Vector3((relativePosition - 0.5f) * moveArea, 0f, -NewPartMarkerDepth);
			Button component = gameObject.GetComponent<Button>();
			int buttonId = newPartMarkers.Count;
			component.SetAction(component.ActionOf<PartListingScrollbarAction>().Set(this, buttonId));
			newPartMarkers.Add(buttonId, new RiseAndSwine.Core.Tuple<GameObject, float>(gameObject, relativePosition));
			return gameObject;
		}

		public void ClearNewPartButtons()
		{
			if (newPartMarkers == null)
			{
				return;
			}
			foreach (KeyValuePair<int, RiseAndSwine.Core.Tuple<GameObject, float>> keyValuePair in newPartMarkers)
			{
				Destroy(newPartMarkers[keyValuePair.Key].Item1);
			}
			newPartMarkers.Clear();
		}

		public void OnNewPartButtonPressed(int id)
		{
			if (newPartMarkers != null && newPartMarkers.ContainsKey(id))
			{
				partListing.SetRelativePosition(newPartMarkers[id].Item2);
			}
		}

		[FormerlySerializedAs("newBtnPrefab")]
		[SerializeField]
		private GameObject newPartMarkerPrefab;

		[FormerlySerializedAs("scrollButtonTf")]
		[SerializeField]
		private Transform scrollThumbTransform;

		[SerializeField]
		private PartListing partListing;

		[SerializeField]
		private PartListingScrollbutton scrollButton;

		[SerializeField]
		private float moveArea;

		private Dictionary<int, RiseAndSwine.Core.Tuple<GameObject, float>> newPartMarkers;

		private bool draggingButton;

		private bool waitingForListToSettle;

		private float lastPartListMovement;
	}
}
