using System.Collections.Generic;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class MenuContraptionManager : MonoBehaviour
	{
		private void Start()
		{
			m_camera = GameObject.FindWithTag("MainCamera").GetComponent<Camera>();
			m_defaultCameraPosition = m_camera.transform.position;
			m_zoomOutPosition = m_defaultCameraPosition;
			Object[] loadedAssets = Resources.LoadAll("MenuContraptions");
			foreach (Object loadedAsset in loadedAssets)
			{
				m_contraptionAssets.Add(loadedAsset as TextAsset);
			}
			ShuffleContraptions();
			CreateContraption();
		}

		private void SetState(State state)
		{
			m_state = state;
			m_timer = 0f;
			if (state == MenuContraptionManager.State.Returning)
			{
				m_cameraStartPosition = m_camera.transform.position;
				m_cameraStartSize = m_camera.orthographicSize;
				m_zoomOutPosition = m_defaultCameraPosition;
			}
			if (state == MenuContraptionManager.State.Default)
			{
				m_cameraTarget = null;
			}
		}

		private Vector3 CameraTargetPosition()
		{
			float cameraDepth = m_camera.transform.position.z;
			float targetX = m_cameraTarget.transform.position.x;
			float targetY = m_cameraTarget.transform.position.y;
			targetX = Mathf.Clamp(targetX, -100f, 100f);
			targetY = Mathf.Clamp(targetY, -10f, 50f);
			return new Vector3(targetX, targetY, cameraDepth);
		}

		private void Update()
		{
			if (m_contraptionAssets.Count == 0)
			{
				return;
			}
			m_timer += Time.deltaTime;
			m_resourceUnloadTimer += Time.deltaTime;
			if (m_resourceUnloadTimer > 600f)
			{
				m_resourceUnloadTimer = 0f;
				Resources.UnloadUnusedAssets();
			}
			float targetWeight = 0.666f;
			float followOrthographicSize = 8f;
			if (m_state == MenuContraptionManager.State.Default)
			{
				if (m_cameraTarget)
				{
					SetState(MenuContraptionManager.State.Zooming);
				}
				else
				{
					CreateContraption();
				}
			}
			else if (m_state == MenuContraptionManager.State.Zooming)
			{
				float zoomDuration = 4f;
				float zoomProgress = MathsUtil.EaseInOutQuad(m_timer, 0f, 1f, zoomDuration);
				Vector3 zoomedTarget = CameraTargetPosition();
				zoomedTarget = targetWeight * zoomedTarget + (1f - targetWeight) * m_defaultCameraPosition;
				m_camera.transform.position = Vector3.Slerp(m_zoomOutPosition, zoomedTarget, zoomProgress);
				m_camera.orthographicSize = Mathf.Lerp(15f, followOrthographicSize, zoomProgress);
				if (m_timer > zoomDuration)
				{
					SetState(MenuContraptionManager.State.Following);
				}
			}
			else if (m_state == MenuContraptionManager.State.ReturnToZoom)
			{
				m_returnTimer += Time.deltaTime;
				float returnToZoomDuration = 5f;
				float returnToZoomProgress = MathsUtil.EaseInOutQuad(m_timer, 0f, 1f, returnToZoomDuration);
				Vector3 returnToZoomTarget = CameraTargetPosition();
				returnToZoomTarget = targetWeight * returnToZoomTarget + (1f - targetWeight) * m_defaultCameraPosition;
				Vector3 zoomedOutPosition = Vector3.Slerp(m_zoomOutPosition, returnToZoomTarget, returnToZoomProgress);
				Vector3 returnToZoomFrom = zoomedOutPosition;
				float returnToZoomBlend = 1f;
				if (m_returnTimer < 4f)
				{
					float restartProgress = MathsUtil.EaseInOutQuad(m_returnTimer, 0f, 1f, 4f);
					returnToZoomFrom = Vector3.Slerp(m_cameraStartPosition, m_zoomOutPosition, restartProgress);
					returnToZoomBlend = MathsUtil.EaseInOutQuad(Mathf.Clamp(m_timer, 0f, 1f), 0f, 1f, 1f);
				}
				m_camera.orthographicSize = Mathf.Lerp(15f, followOrthographicSize, returnToZoomProgress);
				m_camera.transform.position = returnToZoomBlend * zoomedOutPosition + (1f - returnToZoomBlend) * returnToZoomFrom;
				if (m_timer > returnToZoomDuration)
				{
					SetState(MenuContraptionManager.State.Following);
				}
			}
			else if (m_state == MenuContraptionManager.State.Following)
			{
				if (!m_cameraTarget)
				{
					SetState(MenuContraptionManager.State.Returning);
					return;
				}
				Vector3 followTarget = CameraTargetPosition();
				followTarget = targetWeight * followTarget + (1f - targetWeight) * m_defaultCameraPosition;
				m_camera.transform.position = followTarget;
				m_camera.orthographicSize = followOrthographicSize;
				Vector3 targetPosition = m_cameraTarget.transform.position;
				Vector3 cameraPosition = m_camera.transform.position;
				Vector2 halfViewSize = new Vector2(m_camera.orthographicSize * (float)Screen.width / (float)Screen.height, m_camera.orthographicSize);
				float leftViewEdge = -5f + -15f * (float)Screen.width / (float)Screen.height;
				if (targetPosition.x > cameraPosition.x + halfViewSize.x - 5f || targetPosition.x < leftViewEdge - 10f || targetPosition.y > cameraPosition.y + halfViewSize.y - 5f || targetPosition.y < -15f)
				{
					m_contraptionController.StartRemoveTimer(4f);
					SetState(MenuContraptionManager.State.Returning);
				}
				if (m_timer > 30f)
				{
					m_contraptionController.StartRemoveTimer(4f);
					SetState(MenuContraptionManager.State.Returning);
				}
				if (m_contraption.IsMovementStopped())
				{
					m_contraptionController.StartRemoveTimer(4f);
					SetState(MenuContraptionManager.State.Returning);
				}
			}
			else if (m_state == MenuContraptionManager.State.Returning)
			{
				float returningDuration = 4f;
				float returningProgress = MathsUtil.EaseInOutQuad(m_timer, 0f, 1f, returningDuration);
				float returningBlend = MathsUtil.EaseInOutQuad(m_timer, 0f, 1f, returningDuration - 1f);
				Vector3 returningPosition = Vector3.Slerp(m_cameraStartPosition, m_zoomOutPosition, returningProgress);
				m_camera.orthographicSize = Mathf.Lerp(m_cameraStartSize, 15f, returningBlend);
				Vector3 returningFrom = returningPosition;
				if (m_cameraTarget)
				{
					returningFrom = CameraTargetPosition();
					returningFrom = targetWeight * returningFrom + (1f - targetWeight) * m_defaultCameraPosition;
				}
				m_camera.transform.position = returningBlend * returningPosition + (1f - returningBlend) * returningFrom;
				if (m_timer > returningDuration - 1f)
				{
					m_returnTimer = m_timer;
					SetState(MenuContraptionManager.State.ReturnToZoom);
					CreateContraption();
				}
			}
		}

		private void CreateContraption()
		{
			GameObject controllerObject = Instantiate<GameObject>(m_menuContraptionControllerPrefab.gameObject);
			controllerObject.transform.parent = transform;
			controllerObject.transform.localPosition = Vector3.zero;
			m_contraptionController = controllerObject.GetComponent<MenuContraptionController>();
			Contraption contraption = controllerObject.GetComponent<MenuContraptionController>().CreateContraption(m_contraptionAssets[m_contraptionIndex]);
			m_contraption = contraption;
			m_cameraTarget = contraption.FindPig().gameObject;
			m_contraptionIndex++;
			if (m_contraptionIndex >= m_contraptionAssets.Count)
			{
				m_contraptionIndex = 0;
				ShuffleContraptions();
			}
		}

		private void ShuffleContraptions()
		{
			for (int assetIndex = 0; assetIndex < m_contraptionAssets.Count - 1; assetIndex++)
			{
				int index = UnityEngine.Random.Range(assetIndex, m_contraptionAssets.Count);
				TextAsset swappedAsset = m_contraptionAssets[assetIndex];
				m_contraptionAssets[assetIndex] = m_contraptionAssets[index];
				m_contraptionAssets[index] = swappedAsset;
			}
		}

		public GameData m_gameData;

		public MenuContraptionController m_menuContraptionControllerPrefab;

		private List<TextAsset> m_contraptionAssets = new List<TextAsset>();

		private int m_contraptionIndex;

		private Contraption m_contraption;

		private MenuContraptionController m_contraptionController;

		private float m_timer;

		private Camera m_camera;

		private GameObject m_cameraTarget;

		private Vector3 m_defaultCameraPosition;

		private float m_cameraStartSize;

		private Vector3 m_cameraStartPosition;

		private Vector3 m_zoomOutPosition;

		private State m_state;

		private float m_returnTimer;

		private float m_resourceUnloadTimer;

		private enum State
		{
			Default,
			Zooming,
			Following,
			Returning,
			ReturnToZoom
		}
	}
}
