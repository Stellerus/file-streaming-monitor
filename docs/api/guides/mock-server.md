# Mock server (developer sandbox)

You can try every endpoint without the real server: [Prism](https://stoplight.io/open-source/prism) reads
[`reference/openapi.yaml`](../reference/openapi.yaml) and answers with the documented examples. Because the mock is
generated from the same file as the documentation, its answers always match the reference.

```bash
npx @stoplight/prism-cli mock docs/api/reference/openapi.yaml --port 8080
```

Then use the requests from [`examples/api.http`](../examples/api.http) or the Getting Started guide unchanged.

| Want a specific example | Send |
|---|---|
| A named example | header `Prefer: example=twoFiles` |
| A specific status | header `Prefer: code=404` |
| Random data from the schemas | start Prism with `--dynamic` |

```bash
curl -H "Prefer: code=416" -H "Range: bytes=999999999-" http://localhost:8080/api/files/lecture-01.mp4/content
```

The admin web app can run against the mock as well (`cd admin && npm run mock-api` in one terminal,
`npm run dev` in another). Prism checks the presence of the `Authorization` header, not its value, and does
not stream the live event feed — use the real server for those two.
