# Platform Sandbox Matrix

**Статус:** Draft — security requirements and verification plan; no sandbox implementation is claimed.  
**Scope:** Third-party Plugin Host processes and untrusted build/test workers.  
**Primary desktop target:** Windows 11 x64. Other operating systems are future compatibility targets.

## 1. Security objective

Process separation is necessary but is not a complete sandbox. Every worker must start with least privilege, receive only explicit capabilities, and be constrained by OS-enforced resource and process controls where the platform supports them.

The Editor/Engine Host remains the policy authority. A plugin cannot grant permissions to itself, change its sandbox profile, create an unrestricted child process, or use a peer-supplied path as authority. Capabilities are bound to an authenticated worker session and revoked when that session ends.

## 2. Windows 11 baseline

Windows is the first implementation target. The Plugin Host launcher must evaluate and apply the strongest compatible supported profile before the plugin entry point runs.

Required controls:
- Create a dedicated restricted worker identity/token; do not inherit the user's unrestricted primary token.
- Prefer an AppContainer profile for third-party plugins, with an explicit capability set. No network capability and no broad filesystem capability are granted by default.
- Use a per-worker Job Object with kill-on-job-close, process-count limits, memory limits and CPU-rate controls where supported. Child-process creation is denied by policy; breakaway is not allowed.
- Use explicit handle inheritance lists. Do not inherit editor handles, credentials, arbitrary file handles or ambient process handles.
- Create a unique IPC endpoint with an ACL limited to the expected host and worker identity. Bind it to the authenticated session and revoke it on termination.
- Project and asset access is brokered through scoped APIs. Do not grant the plugin direct access to the project root or user profile by default.
- Network access is denied by default. If explicitly granted, the grant is visible, scoped and revocable; prefer a host-side network broker over unrestricted sockets.
- Record the actual applied controls and any unavailable control in the worker's effective security profile.

AppContainer compatibility, filesystem access patterns, plugin runtimes and IPC behavior must be validated in a real Windows 11 test harness before the product claims this profile is enforced. If AppContainer cannot support a plugin type, the fallback must be explicitly weaker, use a restricted token plus Job Object and broker-only resources, and require a separate user trust decision. The fallback must never be labelled equivalent to AppContainer.

### 2.1 Separate Build/Test worker profile

Build Worker is not a plugin and must not inherit plugin permissions. Its restricted profile may launch child processes only through a valid, job-scoped `ProcessGrantId` issued by the trusted Build Supervisor:
- executable identity must match an approved toolchain entry or a verified artifact produced by the current job;
- arguments are passed as an array; shell command strings are prohibited;
- working directory, environment, input/output roots and artifact hashes are bound to the grant;
- descendants remain inside the same Job Object and inherit the same limits; breakaway is denied;
- network remains disabled by default; dependency acquisition is performed by a separate trusted package service;
- process grants expire, are revocable and cannot be reused for another job, artifact or executable.

A test worker executing user game code receives a narrower profile than a compiler worker. It may read only declared project inputs and write only its temporary output area. It receives no plugin capabilities, editor handles, user credentials or unrestricted filesystem access.

## 3. Linux future profile

Before Linux becomes an official target, evaluate and test:
- dedicated unprivileged UID/GID and cleared supplementary groups;
- mount, PID and user namespaces where available;
- `no_new_privs` and a syscall allowlist enforced with seccomp-BPF;
- Landlock or another supported filesystem confinement layer;
- cgroup CPU, memory and process-count limits;
- network namespace isolation and no network by default;
- explicit file descriptor allowlist and brokered IPC.

Kernel version and distribution differences must be detected. If a required control is unavailable, the effective profile must be downgraded and disclosed; the product must not silently claim the full profile.

## 4. macOS future profile

Before macOS becomes an official target, evaluate the supported App Sandbox and code-signing/entitlement model for the actual distribution channel. Do not depend on undocumented or deprecated sandbox interfaces as the sole security boundary. File, network and process entitlements must be minimal and explicit. If the required worker isolation cannot be packaged and verified, plugin execution must be disabled or clearly treated as a weaker trust mode.

## 5. Effective security profile

The host publishes a structured profile for each worker session:
- platform and OS build;
- worker type and plugin identity;
- sandbox profile identifier and version;
- controls requested, applied, unavailable and failed;
- granted capabilities and scope identifiers;
- CPU, memory, process and message quotas;
- network policy;
- filesystem broker scope;
- session ID, start time and expiry/revocation state.

The UI must distinguish **OS sandboxed**, **restricted process only**, and **trusted/unsandboxed**. These labels describe verified controls, not a guarantee against every exploit.

## 6. Failure behavior

- Failure to apply a mandatory control blocks untrusted plugin launch.
- A weaker fallback requires explicit trust confirmation and clear disclosure.
- Worker crash, timeout or quota breach revokes IPC and broker grants before cleanup.
- Worker restart creates a new process identity, endpoint and session; old grants are invalid.
- A worker cannot ask the host to weaken its own sandbox during a session.

## 7. Verification plan

Windows 11 automated and manual tests must cover:
- attempt to read files outside granted project/asset scopes;
- attempt to write outside granted output scopes;
- attempt to access credentials and inherited handles;
- attempt to create child processes or escape the Job Object;
- attempt network access without a grant;
- attempt to connect to another worker's IPC endpoint;
- CPU, memory, process-count and message-flood quota enforcement;
- revocation after crash, timeout, stop and host restart;
- correct effective-profile reporting for every applied/unavailable control.

Linux/macOS platform profiles remain unapproved until their own equivalent test suites pass. Security tests must run against the actual OS sandbox, not only mocked policy decisions.

## 8. Release gates

- No third-party plugin execution in a release build unless the effective security profile is known and the configured minimum profile is satisfied.
- No claim that process isolation alone is a sandbox.
- No claim that an OS control is active without a runtime verification result.
- Every platform profile change requires security review, regression tests and an audit entry.
