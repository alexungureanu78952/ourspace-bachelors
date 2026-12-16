# Generation benchmark results

Date: 2026-12-16. Provider: `openai-compatible` / OpenCode Go, model `deepseek-v4.1-flash`, `json_object` structured output. Generation target: `document` (`profile-prompt-v6`; the full 26-scenario table below was recorded on `profile-prompt-v5` before a targeted prompt-v6 recheck), policy v2. Semantic rubric: `profile-semantic-rubric-v1` (`styleAccuracy`, `layoutFit`, `readability`, `briefAdherence`, each 1–5, plus notes). Scores below are `styleAccuracy/layoutFit/readability/briefAdherence (mean)`.

Command shape:

```powershell
npm run benchmark -- --yes --target document --semantic --out .local/benchmarks
```

Raw reports remain in the ignored `.local/benchmarks/` directory (the two 13-scenario reports are aggregated in `document-full-aggregate.json`).

## Summary — document target (all 26 scenarios)

| Metric                           |            Value |
| -------------------------------- | ---------------: |
| Scenarios                        |               26 |
| Valid/successful builds          |     26/26 (100%) |
| First-try valid                  |   25/26 (96.15%) |
| Mean model calls when succeeded  |            1.038 |
| Generation input / output tokens | 411,174 / 46,417 |
| Mean generation latency          |        22,879 ms |
| Semantic scored                  |     26/26 (100%) |
| Semantic overall mean            |         4.13 / 5 |
| Style accuracy mean              |         4.15 / 5 |
| Layout fit mean                  |         4.15 / 5 |
| Readability mean                 |         4.38 / 5 |
| Brief adherence mean             |         3.85 / 5 |
| Rubric input / output tokens     |  17,317 / 33,929 |

The only repair was `winter-catalog` (`invalid_output > succeeded`, 2 calls). Edge cases requesting unsupported capabilities (hover animation, background/avatar photos, media query) still build inside the policy but score lower on brief adherence, as expected; excluding those three deliberately unsupported edge scenarios, the remaining 23 scenarios average 4.30/5. Named-catalog scenarios average 4.65/5 in this run.

## Prompt v6 targeted recheck

Prompt `profile-prompt-v6` adds a short zero-extra-call guidance block covering mood mapping (display/geometric fonts and strong shadow/hover for neon or playful briefs; `hover:none` for static/calm briefs), surface variety for playful briefs, `showMood:false` for professional/resume/terminal briefs, and the single-wrapper card limitation. The `winter-wonderland` preset now also uses `hover:none` to match its static description.

Re-running the eight low-scoring or representative scenarios on the same provider/rubric:

| Scenario          |       v5 |       v6 |
| ----------------- | -------: | -------: |
| centered-card     |     3.00 |     3.25 |
| dark-neon         |     3.50 |     4.00 |
| pastel-playful    |     3.50 |     3.50 |
| corporate         |     3.50 |     4.25 |
| hi5-catalog       |     3.75 |     4.25 |
| winter-catalog    |     4.75 |     4.50 |
| christmas-catalog |     5.00 |     5.00 |
| scene-catalog     |     4.75 |     5.00 |
| **Subset mean**   | **3.97** | **4.22** |

The subset remained 8/8 successful and first-try valid with mean generation latency 21.4 s (versus 22.9 s on the full v5 run), so the improvement costs no extra model calls and no measurable speed regression. `centered-card` and `pastel-playful` remain below 4 because the document model has no single wrapper component and the rubric remains strict; a full 26-scenario v6 rerun is the next step for the final thesis table.

| Scenario          | Result    | Calls | Gen tokens (in+out) | Rubric scores  |
| ----------------- | --------- | ----: | ------------------: | -------------- |
| minimal-light     | succeeded |     1 |      15,222 + 2,783 | 4/5/4/4 (4.25) |
| dark-neon         | succeeded |     1 |      15,225 + 1,459 | 3/4/4/3 (3.50) |
| nature-serif      | succeeded |     1 |      15,221 + 4,397 | 5/4/5/5 (4.75) |
| myspace-retro     | succeeded |     1 |        15,228 + 933 | 4/5/4/4 (4.25) |
| scene-catalog     | succeeded |     1 |      15,230 + 1,086 | 5/5/4/5 (4.75) |
| newspaper         | succeeded |     1 |      15,229 + 1,129 | 4/4/5/4 (4.25) |
| two-column-grid   | succeeded |     1 |      15,223 + 1,947 | 4/5/4/5 (4.50) |
| centered-card     | succeeded |     1 |      15,222 + 2,288 | 4/2/4/2 (3.00) |
| high-contrast     | succeeded |     1 |      15,224 + 1,683 | 5/4/5/4 (4.50) |
| night-sky         | succeeded |     1 |      15,225 + 3,284 | 5/5/4/5 (4.75) |
| terminal          | succeeded |     1 |      15,224 + 2,181 | 4/5/5/4 (4.50) |
| magazine-hero     | succeeded |     1 |      15,226 + 1,306 | 4/4/4/4 (4.00) |
| warm-cozy         | succeeded |     1 |      15,224 + 1,998 | 5/5/5/5 (5.00) |
| brutalist         | succeeded |     1 |      15,227 + 1,193 | 4/4/4/4 (4.00) |
| pastel-playful    | succeeded |     1 |      15,221 + 1,523 | 3/4/4/3 (3.50) |
| corporate         | succeeded |     1 |        15,219 + 974 | 4/3/4/3 (3.50) |
| ro-mountains      | succeeded |     1 |      15,244 + 2,988 | 4/4/5/4 (4.25) |
| ro-minimal        | succeeded |     1 |      15,230 + 1,904 | 5/5/5/5 (5.00) |
| hi5-catalog       | succeeded |     1 |      15,232 + 1,155 | 4/4/4/3 (3.75) |
| christmas-catalog | succeeded |     1 |      15,234 + 1,069 | 5/5/5/5 (5.00) |
| winter-catalog    | succeeded |     2 |      30,529 + 1,734 | 5/5/5/4 (4.75) |
| material-catalog  | succeeded |     1 |        15,230 + 863 | 5/5/5/5 (5.00) |
| divider-surfaces  | succeeded |     1 |      15,231 + 1,954 | 4/4/4/5 (4.25) |
| edge-hover        | succeeded |     1 |      15,218 + 1,162 | 3/4/4/2 (3.25) |
| edge-images       | succeeded |     1 |      15,218 + 1,621 | 3/2/4/1 (2.50) |
| edge-media-query  | succeeded |     1 |      15,218 + 1,803 | 3/2/4/2 (2.75) |

## Code target sample

A four-scenario code-target smoke run (`minimal-light,dark-neon,christmas-catalog,divider-surfaces`, `--target code --semantic --max-calls 2`) was also recorded:

| Metric                                 |          Value |
| -------------------------------------- | -------------: |
| Scenarios                              |              4 |
| Successful builds                      |      3/4 (75%) |
| First-try valid                        |      3/4 (75%) |
| Generation input / output tokens       | 2,736 / 19,193 |
| Mean generation latency                |      52,560 ms |
| Semantic scored (successful scenarios) |            3/3 |
| Semantic overall mean                  |       4.25 / 5 |

Per scenario: `minimal-light` 4/4/4/5 (4.25), `dark-neon` 3/4/4/4 (3.75) after one transient provider retry, `christmas-catalog` 5/4/5/5 (4.75); `divider-surfaces` hit repeated provider failures and produced no candidate. Code generation is substantially slower per scenario than document generation; the full 26-scenario code comparison remains optional for the thesis evaluation.

## Notes

- The code target remains available for comparison with `--target code`; it is not the default authoring path.
- Rubric calls are separate from generation budgets and tokens; reports include them under `semantic*` fields.
- On OpenCode Go, requests must carry `x-opencode-session`; the rubric uses one deterministic session per scenario.
