using System;
using BlackboardSource;
using UnityEngine;

public abstract class DiceVirtualCameraBase : MonoBehaviour
{
    [SerializeField] CameraState bindToCameraState;
    [SerializeField] BB_CameraState cameraState;

    protected virtual void Awake()
    {
        if (!cameraState)
            return;

        cameraState = cameraState.runtimeCopy as BB_CameraState;
        if (!cameraState)
            return;

        cameraState.cameraState.AddListenerAndUpdate(OnCameraStateChanged);
    }

    private void OnCameraStateChanged(CameraState state)
    {
        // Blackboard listeners can otherwise outlive a camera while the scene
        // is being torn down and invoke this callback on a destroyed object.
        if (!this)
            return;

        gameObject.SetActive(state == bindToCameraState);
    }

    protected virtual void OnDestroy()
    {
        if (cameraState)
            cameraState.cameraState.RemoveListener(OnCameraStateChanged);
    }
}
