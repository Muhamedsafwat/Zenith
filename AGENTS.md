# AGENTS.md: ZENITH DJ

Instructions for AI coding tools. See [README.md](README.md) for the overview,
[software/README.md](software/README.md) for the build steps, and [software/docs/ZENITH_ARCHITECTURE.md](software/docs/ZENITH_ARCHITECTURE.md)
for the design.

## Rules

- Commit, push, or open pull requests and issues only when the user asks.
- Never push to, or open issues or pull requests on, the upstream Mixxx project.
- All text in the app is in English.
- Every control on the ZENITH controller maps to exactly one Mixxx control. A
  skin that names a control which doesn't exist gets a dead button without any
  error, so check that the control exists.
- Keep `software/LICENSE`, the copyright notices and the credits to Mixxx.
- Changing files from Mixxx makes later Mixxx updates harder to merge. Prefer
  new files, and keep changes to existing ones small.
- Run the tests after changing C++ code.

## Layout

- `software/`: the app. Run build and test commands from here.
- `Layout design/`: the controller's design, the 3D-printed buttons and the
  faceplate cutting file.
- `docs/`: the project plan and shared images.

## Architecture

- **ControlObject/ControlProxy:** components talk to each other through
  `[Group],key_name` controls.
- **Engine thread:** real-time audio. No allocations and no locks. It may emit Qt
  signals but cannot receive them.
- **parented_ptr/make_parented:** ownership through the Qt object tree. An object
  must get a parent before its `parented_ptr` is destroyed.
