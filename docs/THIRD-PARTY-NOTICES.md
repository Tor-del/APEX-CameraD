# Third-party notices

APEX CameraD's HLSL glitch, chromatic-aberration and scanline implementation is an **altered native adaptation**, informed by APEX ChatD's effect settings and pmndrs/postprocessing 6.38.2. It is not the original JavaScript implementation. The local noise map is generated at runtime; no bundled noise image from three.js is used.

- postprocessing 6.38.2, Copyright © 2015 Raoul van Rüschen, zlib license: `licenses/postprocessing.txt`. Source: https://github.com/pmndrs/postprocessing
- three.js 0.180.0, MIT license: `licenses/three.txt`. Used as an algorithm reference through ChatD; not a runtime dependency. Source: https://github.com/mrdoob/three.js
- Vortice.Windows 3.8.3 and SharpGen.Runtime, MIT license; native Direct3D bindings: https://github.com/amerkoleci/Vortice.Windows and https://github.com/SharpGenTools/SharpGenTools
- ONNX Runtime 1.24.4, MIT license: https://github.com/microsoft/onnxruntime
- Microsoft DirectML, redistributable runtime shipped through ONNX Runtime NuGet. Its notice/license is retained from the package in `licenses/`.
- MediaPipe Selfie Segmentation ONNX conversion, Apache-2.0, onnx-community: https://huggingface.co/onnx-community/mediapipe_selfie_segmentation
- MediaPipe Face Landmarker ONNX conversions by t9749, Apache-2.0, fixed revision 5c3cc92b90fee044d05504404ed52983b3fd8eab: https://huggingface.co/t9749/mediapipe-face-landmarker-onnx . Original detector/landmarker models © Google, Apache-2.0. Model card: `licenses/face-models-MODEL-CARD.md`; license text: `licenses/Apache-2.0.txt`. Native anchor decoding/ROI/contour conventions follow MediaPipe.
- Original MediaPipe models by Google. Fixed conversion revisions, downloaded filenames and SHA-256 are in `models/manifest.json`. Apache-2.0 text: `licenses/Apache-2.0.txt`.
- .NET / Windows Desktop / ASP.NET Core redistributables: Microsoft's licenses and third-party notices are retained by self-contained publication.
- Segoe UI and Segoe Fluent Icons / Segoe MDL2 Assets are accessed as installed Windows system fonts and are not redistributed.

Reference project: APEX ChatD, https://github.com/Tor-del/APEX-ChatD. Camera processing does not depend on its installation or source directory.

Selected Fluent control templates were adapted from the user-provided APEX ChatD project for the native UI; the copy is marked in Themes/Fluent.xaml. Test-only image `tests/Fixtures/astronaut.png` is the NASA photograph of Eileen Collins distributed by scikit-image; upstream documents it as public domain. It is not included in the installer or portable payload.

- MediaPipe palm/hand landmark ONNX models and preprocessing reference from OpenCV Zoo, revision 48b10fa505aeb51fbd127fc60a5c660040e823b7: https://github.com/opencv/opencv_zoo/tree/48b10fa505aeb51fbd127fc60a5c660040e823b7/models/handpose_estimation_mediapipe and ../palm_detection_mediapipe. Original models by Google; OpenCV Zoo conversion/reference under Apache-2.0. License copies: licenses/opencv-palm-Apache-2.0.txt and licenses/opencv-hand-Apache-2.0.txt. HandInference.cs adapts anchor decoding and aligned crop conventions. Fixed filenames and SHA-256 in models/manifest.json.

- RTMPose-m Body7 ONNX from official OpenMMLab export (e48f03d0_20230504): https://download.openmmlab.com/mmpose/v1/projects/rtmposev1/onnx_sdk/rtmpose-m_simcc-body7_pt-body7_420e-256x192-e48f03d0_20230504.zip . MMPose Apache-2.0 license retained in licenses/mmpose-Apache-2.0.txt. Native affine/SimCC conventions follow the shipped pipeline.json and RTMLib reference; RTMLib Apache-2.0 license: licenses/rtmlib-LICENSE.txt, pinned revision in vendor/rtmpose/revision.txt. Runtime does not depend on these Python packages.

- Native virtual camera source adapts Microsoft Windows-Camera, MIT license, fixed commit `626f8b19c5f367602f2e89c6b314573d3776c9df`: https://github.com/microsoft/Windows-Camera/tree/626f8b19c5f367602f2e89c6b314573d3776c9df/Samples/VirtualCamera . License: `licenses/windows-camera-MIT.txt`. Original notices are retained in the adapted native files.
- Windows Implementation Library (WIL) 1.0.260126.7, MIT license: https://github.com/microsoft/wil . Build dependency pinned and SHA-256 checked by `scripts/Build-VirtualCamera.ps1`; license in `licenses/wil-MIT.txt`.
