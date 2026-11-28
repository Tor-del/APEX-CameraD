# APEX CameraD 1.3.1

- Fix indefinite waiting when disabling the virtual camera: isolate the native Windows camera controller in a hidden helper process.
- Limit shutdown to five seconds and startup to twenty seconds. A stalled helper is terminated without blocking the desktop or holding the frame lock; the virtual camera can be started again.
- Keep the helper tied to the desktop's lifetime. Show when Windows exceeded the shutdown deadline.

Download **Setup x64 EXE** or extract the entire **Portable x64 ZIP**. Windows 10 x64 and Direct3D 11 are required; experimental virtual camera output requires Windows 11 and opt-in component setup.

Lifecycle checks simulate blocked native startup and shutdown without camera registration or physical camera access. External receiving-app compatibility remains subject to manual acceptance.
