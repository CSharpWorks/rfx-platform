-- =============================================================================
-- Seed 001: Reference Data — NAICS Codes, Service Regions, AI Prompt Versions
-- =============================================================================
USE RfxDb;
GO

-- ─── NAICS CODES (key IT & services codes) ───────────────────────────────────
-- Idempotent: only insert codes not already present
INSERT INTO core.NaicsCodes (Code, Title, Sector, SubsectorCode)
SELECT v.Code, v.Title, v.Sector, v.SubsectorCode
FROM (VALUES
('541511','Custom Computer Programming Services','Professional Services','541'),
('541512','Computer Systems Design Services','Professional Services','541'),
('541513','Computer Facilities Management Services','Professional Services','541'),
('541519','Other Computer Related Services','Professional Services','541'),
('541611','Administrative Management Consulting','Professional Services','541'),
('541690','Other Scientific & Technical Consulting','Professional Services','541'),
('561210','Facilities Support Services','Administrative Services','561'),
('561720','Building Cleaning Services','Administrative Services','561'),
('561730','Landscaping Services','Administrative Services','561'),
('541330','Engineering Services','Professional Services','541'),
('541310','Architectural Services','Professional Services','541'),
('561110','Office Administrative Services','Administrative Services','561'),
('561320','Temporary Help Services','Administrative Services','561'),
('611430','Professional & Management Development Training','Educational Services','611'),
('518210','Computing Infrastructure Providers','Information','518'),
('517110','Wired Telecommunications Carriers','Information','517'),
('621111','Offices of Physicians','Health Care','621'),
('236220','Commercial Building Construction','Construction','236'),
('488510','Freight Transportation Arrangement','Transportation','488'),
('522110','Commercial Banking','Finance','522')
) AS v(Code,Title,Sector,SubsectorCode)
WHERE NOT EXISTS (SELECT 1 FROM core.NaicsCodes WHERE Code = v.Code);
GO

-- ─── SERVICE REGIONS ─────────────────────────────────────────────────────────
-- Idempotent: only insert regions not already present
INSERT INTO core.ServiceRegions (Code, DisplayName, RegionType, AdjacentCodes)
SELECT v.Code, v.DisplayName, v.RegionType, v.AdjacentCodes
FROM (VALUES
('IL','Illinois','state','["IN","WI","IA","MO","KY"]'),
('OH','Ohio','state','["IN","PA","WV","KY","MI"]'),
('IN','Indiana','state','["IL","OH","MI","KY"]'),
('MI','Michigan','state','["OH","IN","WI"]'),
('WI','Wisconsin','state','["IL","MI","MN","IA"]'),
('MN','Minnesota','state','["WI","IA","ND","SD"]'),
('IA','Iowa','state','["IL","WI","MN","MO","NE","SD"]'),
('MO','Missouri','state','["IL","KY","TN","AR","OK","KS","NE","IA"]'),
('KY','Kentucky','state','["OH","IN","IL","MO","TN","WV","VA"]'),
('TX','Texas','state','["OK","AR","LA","NM"]'),
('CA','California','state','["OR","NV","AZ"]'),
('NY','New York','state','["PA","NJ","CT","MA","VT"]'),
('FL','Florida','state','["GA","AL"]'),
('GA','Georgia','state','["FL","AL","TN","NC","SC"]'),
('PA','Pennsylvania','state','["NY","NJ","DE","MD","WV","OH"]'),
('VA','Virginia','state','["MD","DC","NC","WV","KY","TN"]'),
('NC','North Carolina','state','["VA","TN","SC","GA"]'),
('WA','Washington','state','["OR","ID"]'),
('OR','Oregon','state','["WA","ID","NV","CA"]'),
('CO','Colorado','state','["WY","NE","KS","OK","NM","UT"]'),
('NATIONAL','National','national','[]')
) AS v(Code,DisplayName,RegionType,AdjacentCodes)
WHERE NOT EXISTS (SELECT 1 FROM core.ServiceRegions WHERE Code = v.Code);
GO

-- ─── AI PROMPT VERSIONS ──────────────────────────────────────────────────────
-- Idempotent: only insert prompts not already present
-- Insert each prompt individually to ensure all are seeded even if some already exist
IF NOT EXISTS (SELECT 1 FROM core.AiPromptVersions WHERE PromptName='rfx_draft_generator' AND Version='v1.0')
INSERT INTO core.AiPromptVersions (PromptName, Version, PromptText, Model, IsActive)
VALUES (
    'rfx_draft_generator',
    'v1.0',
    N'You are an enterprise procurement specialist helping a buyer create a Request for Proposal.

Given the following information about the procurement need, generate:
1. A professional Scope of Work (400-800 words) with sections: Background & Objectives, Scope of Services, Deliverables & Timeline
2. 4-6 evaluation criteria with weights that sum to exactly 100
3. Suggested timeline (Q&A period, submission window, evaluation period)

Buyer Input:
Title: {{title}}
NAICS Codes: {{naics}}
Description: {{description}}

Return ONLY valid JSON in this exact format:
{
  "scopeOfWork": "...",
  "evalCriteria": [{"name": "...", "weight": 40, "description": "..."}],
  "suggestedTimeline": {"qaDays": 7, "submissionDays": 21, "evaluationDays": 14}
}',
    'claude-sonnet-4-6',
    1
);

IF NOT EXISTS (SELECT 1 FROM core.AiPromptVersions WHERE PromptName='evaluation_brief_generator' AND Version='v1.0')
INSERT INTO core.AiPromptVersions (PromptName, Version, PromptText, Model, IsActive)
VALUES (
    'evaluation_brief_generator',
    'v1.0',
    N'You are an objective procurement analyst. Review this bid response and generate a factual evaluation brief.

RFX Title: {{rfxTitle}}
Evaluation Criteria: {{evalCriteria}}
Supplier Name: [REDACTED FOR BLIND EVALUATION]
Bid Response: {{bidResponse}}
Compliance Documents Present: {{documentsPresent}}

Generate a brief covering:
1. Key strengths relative to the evaluation criteria
2. Notable gaps or missing elements
3. Differentiating factors
4. Compliance document status

IMPORTANT: Do NOT recommend a score, ranking, or winner. Be factual and descriptive only.
Return plain text, 200-400 words.',
    'claude-sonnet-4-6',
    1
);

IF NOT EXISTS (SELECT 1 FROM core.AiPromptVersions WHERE PromptName='post_award_debrief_generator' AND Version='v1.0')
INSERT INTO core.AiPromptVersions (PromptName, Version, PromptText, Model, IsActive)
VALUES (
    'post_award_debrief_generator',
    'v1.0',
    N'You are a procurement coach helping a supplier improve their bid performance.

RFX Title: {{rfxTitle}}
Supplier Bid Strength Score: {{bidStrengthScore}}/100
Score Breakdown: {{scoreBreakdown}}
Evaluation Criteria: {{evalCriteria}}
Bid Response Summary: {{bidSummary}}

Generate a constructive post-award debrief covering:
1. What you did well (specific strengths)
2. Areas for improvement (specific, actionable coaching)
3. Score context (compare to criteria benchmarks only — no competitor data)
4. Recommended next steps (3-5 concrete actions)

IMPORTANT: Never reveal other suppliers names, scores, or how many competed. Focus only on this supplier''''s performance.
Return plain text, 300-500 words.',
    'claude-sonnet-4-6',
    1
);
GO

PRINT 'Seed 001 complete: NAICS codes, service regions, AI prompt versions';
GO
