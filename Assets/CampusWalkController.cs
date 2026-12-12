using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterController))]
public sealed class CampusWalkController : MonoBehaviour
{
    [SerializeField] private Camera view;
    [SerializeField] private float walkSpeed = 4f;
    [SerializeField] private float lookSensitivity = 2f;
    [SerializeField] private float fallResetY = -60f;

    private CharacterController controller;
    private Vector3 startPosition;
    private Quaternion startRotation;
    private float pitch;
    private float verticalSpeed;
    private float acceptLookAfter;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        startPosition = transform.position;
        startRotation = transform.rotation;
        pitch = view.transform.localEulerAngles.x;
        if (pitch > 180f)
            pitch -= 360f;
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.R) || transform.position.y < fallResetY)
            ResetToStart();

        if (Input.GetKeyDown(KeyCode.Escape))
            Cursor.lockState = CursorLockMode.None;
        else if (Application.isFocused && Cursor.lockState != CursorLockMode.Locked && Input.GetMouseButtonDown(0))
        {
            Cursor.lockState = CursorLockMode.Locked;
            // Ignore mouse deltas from centering the cursor as it locks.
            acceptLookAfter = Time.unscaledTime + 0.1f;
        }

        float dt = Time.deltaTime;
        Vector3 motion = Vector3.zero;
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            if (Time.unscaledTime >= acceptLookAfter)
            {
                transform.Rotate(0f, Input.GetAxisRaw("Mouse X") * lookSensitivity, 0f);
                pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * lookSensitivity, -85f, 85f);
                view.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }

            Vector2 input = Vector2.ClampMagnitude(
                new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")), 1f);
            motion = (transform.right * input.x + transform.forward * input.y) * walkSpeed;
        }

        verticalSpeed = controller.isGrounded && verticalSpeed < 0f ? -2f : verticalSpeed - 20f * dt;
        motion.y = verticalSpeed;
        controller.Move(motion * dt);
    }

    private void ResetToStart()
    {
        controller.enabled = false;
        transform.SetPositionAndRotation(startPosition, startRotation);
        controller.enabled = true;
        verticalSpeed = 0f;
        pitch = 0f;
        view.transform.localRotation = Quaternion.identity;
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused)
            Cursor.lockState = CursorLockMode.None;
    }

    private void OnDisable() => Cursor.lockState = CursorLockMode.None;
}
