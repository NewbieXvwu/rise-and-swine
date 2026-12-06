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
			Object[] array = Resources.LoadAll("MenuContraptions");
			foreach (Object @object in array)
			{
				m_contraptionAssets.Add(@object as TextAsset);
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
			float z = m_camera.transform.position.z;
			float num = m_cameraTarget.transform.position.x;
			float num2 = m_cameraTarget.transform.position.y;
			num = Mathf.Clamp(num, -100f, 100f);
			num2 = Mathf.Clamp(num2, -10f, 50f);
			return new Vector3(num, num2, z);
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
			float num = 0.666f;
			float num2 = 8f;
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
				float num3 = 4f;
				float t = MathsUtil.EaseInOutQuad(m_timer, 0f, 1f, num3);
				Vector3 vector = CameraTargetPosition();
				vector = num * vector + (1f - num) * m_defaultCameraPosition;
				m_camera.transform.position = Vector3.Slerp(m_zoomOutPosition, vector, t);
				m_camera.orthographicSize = Mathf.Lerp(15f, num2, t);
				if (m_timer > num3)
				{
					SetState(MenuContraptionManager.State.Following);
				}
			}
			else if (m_state == MenuContraptionManager.State.ReturnToZoom)
			{
				m_returnTimer += Time.deltaTime;
				float num4 = 5f;
				float t2 = MathsUtil.EaseInOutQuad(m_timer, 0f, 1f, num4);
				Vector3 vector2 = CameraTargetPosition();
				vector2 = num * vector2 + (1f - num) * m_defaultCameraPosition;
				Vector3 vector3 = Vector3.Slerp(m_zoomOutPosition, vector2, t2);
				Vector3 a = vector3;
				float num5 = 1f;
				if (m_returnTimer < 4f)
				{
					float t3 = MathsUtil.EaseInOutQuad(m_returnTimer, 0f, 1f, 4f);
					a = Vector3.Slerp(m_cameraStartPosition, m_zoomOutPosition, t3);
					num5 = MathsUtil.EaseInOutQuad(Mathf.Clamp(m_timer, 0f, 1f), 0f, 1f, 1f);
				}
				m_camera.orthographicSize = Mathf.Lerp(15f, num2, t2);
				m_camera.transform.position = num5 * vector3 + (1f - num5) * a;
				if (m_timer > num4)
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
				Vector3 vector4 = CameraTargetPosition();
				vector4 = num * vector4 + (1f - num) * m_defaultCameraPosition;
				m_camera.transform.position = vector4;
				m_camera.orthographicSize = num2;
				Vector3 position = m_cameraTarget.transform.position;
				Vector3 position2 = m_camera.transform.position;
				Vector2 vector5 = new Vector2(m_camera.orthographicSize * (float)Screen.width / (float)Screen.height, m_camera.orthographicSize);
				float num6 = -5f + -15f * (float)Screen.width / (float)Screen.height;
				if (position.x > position2.x + vector5.x - 5f || position.x < num6 - 10f || position.y > position2.y + vector5.y - 5f || position.y < -15f)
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
				float num7 = 4f;
				float t4 = MathsUtil.EaseInOutQuad(m_timer, 0f, 1f, num7);
				float num8 = MathsUtil.EaseInOutQuad(m_timer, 0f, 1f, num7 - 1f);
				Vector3 vector6 = Vector3.Slerp(m_cameraStartPosition, m_zoomOutPosition, t4);
				m_camera.orthographicSize = Mathf.Lerp(m_cameraStartSize, 15f, num8);
				Vector3 a2 = vector6;
				if (m_cameraTarget)
				{
					a2 = CameraTargetPosition();
					a2 = num * a2 + (1f - num) * m_defaultCameraPosition;
				}
				m_camera.transform.position = num8 * vector6 + (1f - num8) * a2;
				if (m_timer > num7 - 1f)
				{
					m_returnTimer = m_timer;
					SetState(MenuContraptionManager.State.ReturnToZoom);
					CreateContraption();
				}
			}
		}

		private void CreateContraption()
		{
			GameObject gameObject = Instantiate<GameObject>(m_menuContraptionControllerPrefab.gameObject);
			gameObject.transform.parent = transform;
			gameObject.transform.localPosition = Vector3.zero;
			m_contraptionController = gameObject.GetComponent<MenuContraptionController>();
			Contraption contraption = gameObject.GetComponent<MenuContraptionController>().CreateContraption(m_contraptionAssets[m_contraptionIndex]);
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
			for (int i = 0; i < m_contraptionAssets.Count - 1; i++)
			{
				int index = UnityEngine.Random.Range(i, m_contraptionAssets.Count);
				TextAsset value = m_contraptionAssets[i];
				m_contraptionAssets[i] = m_contraptionAssets[index];
				m_contraptionAssets[index] = value;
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
