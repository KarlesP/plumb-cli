"""A stand-in Azure DevOps server for the smoke tests.

Serves the two endpoints `plumb variable search` actually calls, with responses
shaped like the real server's. It exists so the smoke tests exercise the whole
path — argument parsing, authentication, the api-version handler, paging,
rendering — rather than only checking that `--help` prints something.

Deliberately not a mock of our own client: it speaks HTTP, so a change that
breaks the wire format fails here. Mocking the wrapper would pass regardless,
which is the mistake the original test suite made.

Usage:
    python mock_server.py [port]

Prints the port it bound to on the first line of stdout, then serves until
killed. Port 0 lets the OS choose, which avoids a race when two runs overlap.
"""

import json
import sys
from http.server import BaseHTTPRequestHandler, HTTPServer

PROJECTS = {
    "count": 1,
    "value": [
        {
            "id": "0dbc50c9-6f8f-4991-8d76-38634760c309",
            "name": "Test",
            "state": "wellFormed",
            "visibility": "private",
        }
    ],
}

VARIABLE_GROUPS = {
    "count": 2,
    "value": [
        {
            "id": 1,
            "name": "Payments_DEV_web01",
            "type": "Vsts",
            "variables": {
                "AiTags": {"value": "enabled", "isSecret": False},
                "ApiKey": {"value": "must-never-be-printed", "isSecret": True},
            },
        },
        {
            "id": 2,
            "name": "Reporting_UAT_web02",
            "type": "Vsts",
            "variables": {"AiTags": {"value": "disabled", "isSecret": False}},
        },
    ],
}


# One entry per resource the manifest asks about, shaped like a real OPTIONS
# response. "tokens"-style unreleased resources are covered by the unit tests;
# here the point is only that `plumb doctor` completes and caches.
AREAS = {
    "distributedtask": ["variablegroups"],
    "core": ["projects"],
    "git": ["repositories", "refs", "annotatedtags", "commits"],
    "wit": ["workItems"],
}


def _area_payload(area):
    return {
        "count": len(AREAS[area]),
        "value": [
            {
                "id": f"00000000-0000-0000-0000-{i:012d}",
                "area": area,
                "resourceName": name,
                "routeTemplate": "{project}/_apis/{area}/{resource}",
                "resourceVersion": 1,
                "minVersion": "1.0",
                "maxVersion": "7.2",
                "releasedVersion": "7.1",
            }
            for i, name in enumerate(AREAS[area])
        ],
    }


class Handler(BaseHTTPRequestHandler):
    def do_OPTIONS(self):  # noqa: N802 - name fixed by BaseHTTPRequestHandler
        if not self.headers.get("Authorization"):
            self.send_error(401, "Unauthorized")
            return

        area = self.path.rstrip("/").rsplit("/", 1)[-1]
        if area not in AREAS:
            self.send_error(404, "no such area: " + area)
            return

        self._json(_area_payload(area))

    def do_GET(self):  # noqa: N802 - name fixed by BaseHTTPRequestHandler
        # Every request must be authenticated. An unauthenticated 200 would let a
        # broken authenticator pass the smoke tests.
        if not self.headers.get("Authorization"):
            self.send_error(401, "Unauthorized")
            return

        # The api-version must be present. The client used to send none at all on
        # GETs, which left the server free to choose; asserting it here keeps that
        # from coming back.
        if "api-version=" not in self.path:
            self.send_error(400, "no api-version")
            return

        if "/_apis/git/repositories" in self.path:
            self._json({"count": 0, "value": []})
        elif "/_apis/projects" in self.path:
            self._json(PROJECTS)
        elif "/_apis/distributedtask/variablegroups" in self.path:
            self._json(VARIABLE_GROUPS)
        else:
            self.send_error(404, "not mocked: " + self.path)

    def _json(self, payload):
        body = json.dumps(payload).encode()
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def log_message(self, fmt, *args):
        # Requests go to stderr so stdout carries only the port line.
        sys.stderr.write("mock: " + (fmt % args) + "\n")


if __name__ == "__main__":
    port = int(sys.argv[1]) if len(sys.argv) > 1 else 0
    server = HTTPServer(("127.0.0.1", port), Handler)
    print(server.server_address[1], flush=True)
    server.serve_forever()
