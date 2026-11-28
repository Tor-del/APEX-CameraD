---
license: apache-2.0
tags: [onnx, face, mediapipe, face-landmarks, blendshapes]
---
# MediaPipe Face Landmarker — ONNX

ONNX conversions (tf2onnx, opset 13) of the three models inside Google's
MediaPipe **Face Landmarker** task (`face_landmarker.task`, float16 v1),
licensed **Apache-2.0** by Google:

| file | input | output |
|---|---|---|
| `face_detector.onnx` | `input` [1,128,128,3] RGB in [-1,1] | `regressors` [1,896,16], `classificators` [1,896,1] (BlazeFace short range) |
| `face_landmarks_detector.onnx` | [1,256,256,3] RGB in [0,1] | 478 x (x,y,z) in crop pixels [1,1,1,1434], face presence logit |
| `face_blendshapes.onnx` | [1,146,2] landmark x,y (image pixels) | 52 blendshape scores |

`blendshape_subset.json`: the 146 landmark indices the blendshape model
reads (MediaPipe `face_blendshapes_graph.cc`).

Checked against the official MediaPipe Tasks FaceLandmarker on 300 LFW
photos: faces found 336 vs 335; landmark error 0.8 % of face width (p95
1.05 %); blendshape mean abs difference 0.010 (p95 0.024).

Used by MovieZam's face tracking. Original models: © Google, Apache-2.0
(https://ai.google.dev/edge/mediapipe/solutions/vision/face_landmarker).
