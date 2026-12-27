# Shared contracts

Housing owns the [request](housing/v1/get-invoice-request.schema.json) and
[successful result](housing/v1/invoice.schema.json) for `invoice.get` v1.
These JSON Schemas define the public fields for both languages. The Assistant
owns the [message envelopes](Assistant). Each service declares its tools'
[risk levels](Assistant/RiskLevel.cs). The future host must supply the
authenticated operator and the authorized Housing owner separately.

## Generate and verify

Run these commands from the repository root with Python 3.13. Generation uses
only the standard library and local inputs. The generator supports the closed
object shapes in these two schemas and the local amount reference.

```sh
python3 -B contracts/generate.py
python3 -B contracts/generate.py --check
python3 -B -m unittest discover -s contracts/housing/tests
```

Commit the schemas and generated files together. CI runs the read-only
`--check` on the checkout before any regeneration. It fails for missing,
edited or extra generated files. Review obsolete files explicitly when
changing the output set. Both test suites use the [same fixtures](housing/fixtures).
Run the C# suite with `dotnet test Assistant.slnx` from the repository root.

## Use the bindings

- Reference [Housing.Contracts.csproj](housing/Housing.Contracts.csproj) for
  `Housing.Contracts.V1`. Use `FromJson` and `ToJson` on the generated records.
- Add `contracts/housing/generated/python` to the Python import path and import
  `GetInvoiceRequest`, `Invoice` and `InvoiceStatus` from `housing_contracts.v1`.
  Use `from_json` and `to_json` on the frozen dataclasses.

The request contains only the invoice number. Decode a successful MCP
`structuredContent` object and check its number against the authorized lookup.
Both codecs reject empty numbers and numbers made up entirely of Unicode
whitespace or the separators U+001C through U+001F. They preserve all characters
in a nonblank number. Applications must check the lookup format separately.

The codecs reject duplicate or extra fields. Amounts are fixed-point strings
with a maximum scale of 28 and a 96-bit unsigned coefficient after removing
redundant fractional zeros. Dates use `yyyy-MM-dd`. Omit absent dates.

## Assistant integration

The [MCP catalog](../src/Assistant.Infrastructure/Mcp/McpToolCatalog.cs)
checks the registered service `housing`, tool `invoice.get`, both embedded
v1 schemas and `_meta.riskLevel` of `Read`. Application code uses the qualified
operation `housing.invoice.get`. For example, the arguments are `{"number":"A01"}`.
The operator and landlord come from the authenticated host scope.

The [MCP client](../src/Assistant.Infrastructure/Mcp/McpToolClient.cs) checks
the host's authorization again at invocation. A valid invoice with the requested
number becomes `ToolResult(TaskId, Content)`. A definite rejection requires
`isError: true` and a positive integer `_meta.errorCode`. It becomes a
`ToolException` for Housing. A missing or malformed outcome stops the run.

The [message envelopes](Assistant) are available for channel design.
Neither runner takes `IncomingMessage` or returns `OutgoingMessage`.
The current Application uses the shared `RiskLevel` enum. See the
[Presentation handoff](../docs/domain-map.md#9-presentation-handoff) for runner inputs and outputs.

## Compatibility

Publish incompatible changes under a new version and migrate consumers
explicitly. Keep v1 available until its consumers have switched. Discovery
must match both approved schemas and the registered service.

Housing still exposes gRPC. Assistant tests exercise the bindings against
shared fixtures and the client against simulated MCP responses.
Live calls require a Housing MCP endpoint and host wiring.
See [ADR-81](../docs/decisions.md#adr-81--mcp-and-generated-business-contracts)
and [ADR-93](../docs/decisions.md#adr-93--assistant-storage-and-external-adapters).
