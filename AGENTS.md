# Project workflow

- User preference (2026-09-13): after implementing and verifying requested changes in this project, synchronize them to Encore staging unless the user explicitly asks not to deploy.
- Commit only the files relevant to the request. The established staging deployment is `git push encore HEAD:master`; verify rollout and live service responses before reporting completion.
- Staging dashboard: https://staging-hello-8shi.encr.app/admin/dashboard
