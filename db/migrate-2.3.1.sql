-- 玄铁栈道 EquiLedger · 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
-- 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。

-- 2.3.1–2.3.4 运行库补建（与 init.sql 同源；新装库无需执行）
BEGIN;
CREATE TABLE IF NOT EXISTS proj.invoices (
    invoice_id TEXT PRIMARY KEY,
    invoice_no TEXT NOT NULL DEFAULT '',
    direction TEXT NOT NULL,
    kind TEXT NOT NULL DEFAULT '数电普票',
    counterparty TEXT NOT NULL,
    item_name TEXT NOT NULL DEFAULT '',
    tax_class_code TEXT NOT NULL DEFAULT '',
    amount NUMERIC(19,4) NOT NULL,
    tax_rate NUMERIC(9,4) NOT NULL DEFAULT 0,
    tax_amount NUMERIC(19,4) NOT NULL DEFAULT 0,
    total NUMERIC(19,4) NOT NULL,
    issued_on DATE NOT NULL,
    period CHAR(7) NOT NULL,
    status TEXT NOT NULL DEFAULT 'Issued',
    use_confirmed BOOLEAN NOT NULL DEFAULT FALSE,
    book_confirmed BOOLEAN NOT NULL DEFAULT FALSE,
    verify_status TEXT NOT NULL DEFAULT 'Unverified',
    verify_ref TEXT NOT NULL DEFAULT '',
    red_of TEXT,
    confirm_no TEXT NOT NULL DEFAULT '',
    confirm_status TEXT NOT NULL DEFAULT '',
    confirm_deadline TIMESTAMPTZ,
    file_hash TEXT NOT NULL DEFAULT '', file_name TEXT NOT NULL DEFAULT '', stored_path TEXT NOT NULL DEFAULT '',
    links JSONB NOT NULL DEFAULT '{}',
    match_status TEXT NOT NULL DEFAULT 'Unchecked',
    resolution_no TEXT,
    source_event_id UUID NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_invoices_no ON proj.invoices(invoice_no) WHERE invoice_no <> '';
GRANT SELECT, INSERT, UPDATE ON proj.invoices TO equi_app;
CREATE TABLE IF NOT EXISTS proj.dilution_impacts (
    id BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    party_id TEXT NOT NULL,
    before_ratio NUMERIC(9,6) NOT NULL, after_ratio NUMERIC(9,6) NOT NULL,
    subscribed NUMERIC(19,4) NOT NULL, paid_in NUMERIC(19,4) NOT NULL,
    source_event_id UUID NOT NULL
);
GRANT SELECT, INSERT ON proj.dilution_impacts TO equi_app;
CREATE TABLE IF NOT EXISTS proj.capital_calls (
    call_id TEXT PRIMARY KEY, party_id TEXT NOT NULL, amount NUMERIC(19,4) NOT NULL,
    called_on DATE NOT NULL, grace_deadline DATE NOT NULL,
    status TEXT NOT NULL DEFAULT 'Called',
    source_event_id UUID NOT NULL
);
GRANT SELECT, INSERT, UPDATE ON proj.capital_calls TO equi_app;
CREATE TABLE IF NOT EXISTS proj.contract_templates (
    template_id TEXT NOT NULL, version INT NOT NULL,
    name TEXT NOT NULL, category TEXT NOT NULL,
    body TEXT NOT NULL, variables JSONB NOT NULL DEFAULT '[]',
    legal_notes TEXT NOT NULL DEFAULT '',
    status TEXT NOT NULL DEFAULT 'Active',
    resolution_no TEXT NOT NULL DEFAULT '',
    created_at TIMESTAMPTZ NOT NULL, source_event_id UUID NOT NULL,
    PRIMARY KEY (template_id, version)
);
GRANT SELECT, INSERT, UPDATE ON proj.contract_templates TO equi_app;
CREATE TABLE IF NOT EXISTS proj.compliance_filings (
    filing_id TEXT PRIMARY KEY, kind TEXT NOT NULL,
    ref_year INT NOT NULL DEFAULT 0, ref_id TEXT NOT NULL DEFAULT '',
    status TEXT NOT NULL DEFAULT 'Filed', detail JSONB NOT NULL DEFAULT '{}',
    filed_on DATE NOT NULL, source_event_id UUID NOT NULL
);
GRANT SELECT, INSERT, UPDATE ON proj.compliance_filings TO equi_app;
CREATE TABLE IF NOT EXISTS proj.archive_retention_rules (
    rule_id TEXT PRIMARY KEY, category TEXT NOT NULL, retention TEXT NOT NULL, basis TEXT NOT NULL
);
INSERT INTO proj.archive_retention_rules(rule_id,category,retention,basis) VALUES
 ('RET-01','会计凭证（原始/记账）','30年','会计档案管理办法（财政部 国家档案局令第79号）附表'),
 ('RET-02','会计账簿（总账/明细账/日记账）','30年','会计档案管理办法附表'),
 ('RET-03','年度财务会计报告','永久','会计档案管理办法附表'),
 ('RET-04','月度/季度财务会计报告','10年','会计档案管理办法附表'),
 ('RET-05','银行对账单/余额调节表/纳税申报表','10年','会计档案管理办法附表'),
 ('RET-06','会计档案移交/保管/销毁清册','永久','会计档案管理办法附表'),
 ('RET-07','合同文本与履约记录','永久（本系统入链不删除）','民法典合同编＋本系统Append-Only设计'),
 ('RET-08','离职员工档案','离职后至少2年（本系统保留）','劳动合同法第50条'),
 ('RET-09','工资支付记录','至少2年（建议30年随凭证）','工资支付暂行规定第6条'),
 ('RET-10','电子会计档案（数电票XML/OFD原件）','随对应档案期限，满足四条件可仅电子归档','财会〔2020〕6号；财会〔2025〕9号')
ON CONFLICT (rule_id) DO NOTHING;
GRANT SELECT ON proj.archive_retention_rules TO equi_app;
ALTER TABLE proj.employees ADD COLUMN IF NOT EXISTS contract_kind TEXT NOT NULL DEFAULT 'Labor';
ALTER TABLE proj.company ADD COLUMN IF NOT EXISTS equity_mode TEXT NOT NULL DEFAULT 'Percent';
ALTER TABLE proj.company ADD COLUMN IF NOT EXISTS equity_absolute JSONB NOT NULL DEFAULT '{}';
ALTER TABLE proj.contracts ADD COLUMN IF NOT EXISTS template_id TEXT;
ALTER TABLE proj.contracts ADD COLUMN IF NOT EXISTS template_version INT NOT NULL DEFAULT 0;
COMMIT;