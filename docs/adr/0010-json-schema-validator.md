# 0010. JSON Schema validator

- Status: Accepted
- Plan decision: D10

## Context

The conformance suite validates OPDS 2.0 and Readium Web Publication Manifest documents against their JSON Schemas.

## Decision

Use NJsonSchema (MIT). JsonSchema.Net was rejected because its binaries are distributed under the Open Source Maintenance Fee EULA.

## Consequences

Remote `$ref`s are resolved offline from the local schema cache (ADR 0011).
