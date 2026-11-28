# Demonstration recordings

The overview videos concatenate the four Getting started clips: camera, effects, background and OBS. English and Russian versions show the actual localized UI. The OBS URL is a nonfunctional example.

The English recognition video records the actual application with an image-only capture helper. A NASA face crop, four public MediaPipe hand fixtures and a cropped MediaPipe upper-body fixture are processed by the bundled models. The consent dialog is real; the event panel displays actual authenticated WebSocket messages from a read-only demonstration client. No tokens are shown. Static fixtures do not establish live-camera accuracy or performance.

Face: Eileen Collins, NASA Great Images, public domain as described by scikit-image v0.25.2: https://github.com/scikit-image/scikit-image/blob/v0.25.2/skimage/data/astronaut.png

Hands/body: `thumb_up.jpg`, `right_hands.jpg`, `fist.jpg`, `victory.jpg`, `pose.jpg`, from https://storage.googleapis.com/mediapipe-assets/ . Upstream test references: https://github.com/google-ai-edge/mediapipe/tree/master/mediapipe/tasks/python/test/vision . Model/reference notices are retained under `licenses/`; see `tests/Fixtures/NOTICE.md` for provenance.

Cursor and captions are recording annotations. Raw fixtures are not in the application payload. README MP4s are repository/release assets rather than installed resources; the built-in guide retains its own localized clips.
