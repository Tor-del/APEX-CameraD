`astronaut.png`: photograph of Eileen Collins from NASA Great Images, distributed with scikit-image v0.25.2.

Source: https://github.com/scikit-image/scikit-image/blob/v0.25.2/skimage/data/astronaut.png

Upstream documentation: https://github.com/scikit-image/scikit-image/blob/v0.25.2/skimage/data/_fetchers.py (astronaut function). It states: "No known copyright restrictions, released into the public domain."

Used only as a functional/visual test fixture. No user camera images are used in automated checks.

Hand fixtures (test-only, excluded from installer/portable): thumb_up.jpg, right_hands.jpg, pointing_up.jpg, fist.jpg, victory.jpg from https://storage.googleapis.com/mediapipe-assets/ . Official MediaPipe hand tests reference these assets: https://github.com/google-ai-edge/mediapipe/blob/master/mediapipe/tasks/python/test/vision/hand_landmarker_test.py . Used to check real image inference without accessing a user camera. Model/reference Apache-2.0 licenses are retained in licenses/.

pose.jpg: official MediaPipe test asset https://storage.googleapis.com/mediapipe-assets/pose.jpg . Tests use the original and an upper-body crop (170,180,650,250); never installed with the app. Model comparison also uses a head-and-shoulders crop of the public NASA portrait. No user camera image is used.

attachment-test.mp4 is a synthetic 2-second 128×96 color testsrc2 clip generated locally with FFmpeg (10 FPS, H.264/yuv420p, no audio). It is used only to verify actual Windows video decode and GPU overlays. The red circle PNG used by smoke tests is generated mathematically, contains no source photo, and is written under artifacts/. Neither fixture is installed with the app.
