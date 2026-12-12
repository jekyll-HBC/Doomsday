using UnityEngine;

/// <summary>Switches between the aligned street view and the original campus mesh.</summary>
[DisallowMultipleComponent]
public sealed class CampusStreetViewToggle : MonoBehaviour
{
    [SerializeField] private GameObject streetView;
    [SerializeField] private MeshRenderer[] campusSurfaces;

    private void Update()
    {
        if (!Input.GetKeyDown(KeyCode.V))
            return;

        bool showStreetView = !streetView.activeSelf;
        streetView.SetActive(showStreetView);
        foreach (MeshRenderer surface in campusSurfaces)
            surface.enabled = !showStreetView;
    }
}
