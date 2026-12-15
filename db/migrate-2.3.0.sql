-- 玄铁栈道 EquiLedger · 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
-- 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。

-- 玄铁栈道 EquiLedger · 2.3.0 运行库幂等迁移（init.sql 仅首初始化执行；已运行实例用本脚本补建）
-- 用法：docker exec -i equiledger-db psql -U equi -d equiledger < db/migrate-2.3.0.sql
BEGIN;
ALTER TABLE proj.company ADD COLUMN IF NOT EXISTS region_province TEXT NOT NULL DEFAULT '';
ALTER TABLE proj.company ADD COLUMN IF NOT EXISTS region_city TEXT NOT NULL DEFAULT '';
ALTER TABLE proj.company ADD COLUMN IF NOT EXISTS region_zone TEXT NOT NULL DEFAULT 'Urban';
ALTER TABLE proj.company ADD COLUMN IF NOT EXISTS vat_taxpayer_type TEXT NOT NULL DEFAULT 'SmallScale';
ALTER TABLE proj.company ADD COLUMN IF NOT EXISTS vat_period TEXT NOT NULL DEFAULT 'Month';
ALTER TABLE proj.company ADD COLUMN IF NOT EXISTS invoice_quota NUMERIC(19,4) NOT NULL DEFAULT 0;
ALTER TABLE proj.company ADD COLUMN IF NOT EXISTS established_date DATE;
ALTER TABLE proj.company ADD COLUMN IF NOT EXISTS contribution_deadline DATE;
ALTER TABLE proj.company ADD COLUMN IF NOT EXISTS accounting_standard TEXT NOT NULL DEFAULT 'SmallEnterprise';
ALTER TABLE proj.company ADD COLUMN IF NOT EXISTS registration_liaison TEXT NOT NULL DEFAULT '';
ALTER TABLE proj.company ADD COLUMN IF NOT EXISTS dormant_until DATE;
ALTER TABLE proj.todos ADD COLUMN IF NOT EXISTS due_at DATE;

CREATE TABLE IF NOT EXISTS proj.tax_region_rates (
    region_code TEXT PRIMARY KEY,
    capital_city TEXT NOT NULL DEFAULT '',
    urban_rate NUMERIC(9,4) NOT NULL DEFAULT 0.07,
    county_rate NUMERIC(9,4) NOT NULL DEFAULT 0.05,
    other_rate NUMERIC(9,4) NOT NULL DEFAULT 0.01,
    edu_rate NUMERIC(9,4) NOT NULL DEFAULT 0.03,
    local_edu_rate NUMERIC(9,4) NOT NULL DEFAULT 0.02,
    half_reduction BOOLEAN NOT NULL DEFAULT TRUE,
    disability_ratio NUMERIC(9,4) NOT NULL DEFAULT 0.015,
    disability_exempt_headcount INT NOT NULL DEFAULT 30,
    policy_ref TEXT NOT NULL DEFAULT '',
    origin TEXT NOT NULL DEFAULT 'Seed',
    source_event_id UUID
);
GRANT SELECT, INSERT, UPDATE ON proj.tax_region_rates TO equi_app;

CREATE TABLE IF NOT EXISTS proj.vat_credit_carryforward (
    period CHAR(7) PRIMARY KEY, amount NUMERIC(19,4) NOT NULL, source_event_id UUID NOT NULL
);
GRANT SELECT, INSERT, UPDATE ON proj.vat_credit_carryforward TO equi_app;

CREATE TABLE IF NOT EXISTS proj.revenue_gross (
    source_event_id UUID PRIMARY KEY, period CHAR(7) NOT NULL, amount NUMERIC(19,4) NOT NULL
);
GRANT SELECT, INSERT ON proj.revenue_gross TO equi_app;
COMMIT;