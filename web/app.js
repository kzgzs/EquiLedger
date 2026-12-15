/* 玄铁栈道 EquiLedger · 企业智能计算治理系统
 * 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
 * 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。 */
let TOKEN = localStorage.getItem('equi_token') || '';
let ME = null;
const $ = id => document.getElementById(id);
const esc = s => String(s ?? '').replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));

// ---------- 明暗主题（并入风格菜单，不再单独放按钮） ----------
function applyTheme(t) {
  document.documentElement.dataset.theme = t;
  localStorage.setItem('equi_theme', t);
}
applyTheme(localStorage.getItem('equi_theme') || 'dark');

// ---------- 界面风格（参考 VoltAgent/awesome-design-md 大咖设计体系；与明暗组合） ----------
const STYLES = [
  { id: '', name: '玄铁默认', desc: '墨青底·松绿主色·账本气质' },
  { id: 'stripe', name: 'Stripe 紫韵', desc: '支付基础设施·紫渐变·轻字重优雅' },
  { id: 'vercel', name: 'Vercel 极简', desc: '黑白精度·几何无衬线·发丝线' },
  { id: 'apple', name: 'Apple 留白', desc: '高级留白· SF 系·影院级克制' },
  { id: 'anthropic', name: 'Anthropic 暖纸', desc: '暖象牙纸·陶土主色·衬线标题' },
  { id: 'volt', name: 'VoltAgent 夜翠', desc: 'void 黑·翡翠主色·终端原生' },
  { id: 'airbnb', name: 'Airbnb 暖珊瑚', desc: '暖珊瑚·圆角亲和·照片驱动' }
];
function applyStyle(s) {
  if (s) document.documentElement.dataset.style = s; else delete document.documentElement.dataset.style;
  localStorage.setItem('equi_style', s || '');
}
function openStyleMenu() {
  const curStyle = localStorage.getItem('equi_style') || '';
  const curTheme = document.documentElement.dataset.theme || 'dark';
  $('modalTitle').textContent = '界面风格与明暗（共 14 种观感）';
  $('modalBody').innerHTML =
    '<div class="theme-seg">' +
      `<button type="button" class="${curTheme === 'light' ? 'on' : ''}" onclick="pickTheme('light')">☀️ 明亮模式</button>` +
      `<button type="button" class="${curTheme === 'dark' ? 'on' : ''}" onclick="pickTheme('dark')">🌙 暗黑模式</button>` +
    '</div><div class="cards">' + STYLES.map(s =>
    `<div class="card" style="cursor:pointer" onclick="applyStyle('${s.id}');closeModal()"><div class="k">${esc(s.name)}${curStyle === s.id ? ' ✓' : ''}</div><div class="hint">${esc(s.desc)}</div></div>`).join('') + '</div><p class="hint">先在上面选明亮或暗黑，再点喜欢的风格卡片；7 套风格 × 2 种明暗共 14 种观感，选择只存在本机浏览器，换电脑不影响系统数据。</p>';
  $('modal').style.display = 'flex';
}
function pickTheme(t) { applyTheme(t); openStyleMenu(); }
applyStyle(localStorage.getItem('equi_style') || '');

// ---------- 版本号：以后端 /api/version 为唯一来源 ----------
let EQU_VERSION = '';
async function loadVersion() {
  try {
    const r = await fetch('/api/version').then(x => x.json());
    EQU_VERSION = r.version || '';
    document.querySelectorAll('[data-ver]').forEach(el => { el.textContent = 'v' + EQU_VERSION; });
  } catch (e) { /* 版本号不影响主功能，取不到就留空 */ }
}

async function api(path, method = 'GET', body) {
  const opt = { method, headers: { 'Authorization': 'Bearer ' + TOKEN } };
  if (body !== undefined) { opt.headers['Content-Type'] = 'application/json'; opt.body = JSON.stringify(body); }
  const r = await fetch(path, opt);
  const j = await r.json().catch(() => ({}));
  if (TOKEN && (r.status === 401 || (r.status === 403 && j.error === '未登录'))) { idleOut('登录状态已失效（长时间无操作或会话过期），请重新登录。'); throw new Error(j.error || '登录已失效'); }
  if (!r.ok) throw new Error(j.error || ('HTTP ' + r.status));
  return j;
}

function table(cols, rows, fmt = {}) {
  if (!rows || !rows.length) return '<p class="hint">暂无数据</p>';
  let h = '<table><tr>' + cols.map(c => `<th>${esc(c[1])}</th>`).join('') + '</tr>';
  for (const r of rows) {
    h += '<tr>' + cols.map(c => {
      let v = r[c[0]];
      if (fmt[c[0]]) v = fmt[c[0]](v, r);
      else if (v !== null && typeof v === 'object') v = '<span class="hint">' + esc(human(v)) + '</span>';
      const num = typeof r[c[0]] === 'number' ? ' class="num"' : '';
      return `<td${num}>${v ?? ''}</td>`;
    }).join('') + '</tr>';
  }
  return h + '</table>';
}
const money = v => v == null ? '' : Number(v).toLocaleString('zh-CN', { minimumFractionDigits: 2 });
const tag = (v, map) => `<span class="tag ${map[v] || 'dim'}">${esc(v)}</span>`;

// ---------- 中文对照（不影响任何功能，仅显示层） ----------
const EVENT_CN = {
  InvoiceRegistered: '发票登记', InvoiceVerified: '发票验真结论', InvoiceUsageConfirmed: '进项用途确认', InvoiceRedFlushed: '发票红冲', InvoiceRedConfirmed: '红字确认单录入',
  ComplianceFiled: '合规备案回执', CapitalCallIssued: '股东催缴书', CapitalCallForfeited: '股东失权执行', CompanyDormant: '歇业备案', CompanyResume: '恢复营业',
  ContractTemplateSaved: '合同模板保存', EquityModeSet: '股权计量模式执行',
  CompanyFounded: '公司设立', ResolutionRecorded: '决议入链（线下纪要）', ResolutionProposed: '发起议案', ResolutionVoted: '股东表决',
  CapitalPaidIn: '实缴到账', RevenueRecorded: '收入确认', ExpenseRecorded: '费用报销', RuleActivated: '规则生效',
  ContractSigned: '合同签署', ContractAccessed: '私密合同查阅', ContractMilestonePerformed: '合同履约里程碑', ContractArchived: '合同归档', DonationMade: '对外捐赠', TaxPolicyFetched: '税务政策抓取', TaxPolicyActivated: '税务政策生效', EmployeeHired: '员工入职', PayrollRun: '工资计算发放',
  BonusGranted: '一次性奖金', EmployeeLeft: '员工离职结算', ShareSubscription: '增资认缴', ShareTransfer: '股权转让',
  ShareExit: '退股', ShareholderDeceased: '股东离世登记', DividendApproved: '分红方案批准', DividendPaid: '分红支付',
  SalesOrderConfirmed: '销售订单确认', CollectionReceived: '回款登记', BankFlowImported: '银行流水导入',
  CompanyTaxProfileSet: '税务与登记变更', ComplianceCalendarRun: '合规日历运行', VatGeneralDeclared: '一般纳税人期间结算',
  PeriodClosed: '期间结账', CorrectionRecorded: '红字更正', ModuleSwitchChanged: '模块开关变更',
  InvestorQualified: '合格投资者认定', InvestmentReceived: '投资款到账', RelationDeclared: '关联关系申报',
  InvestmentMade: '对外投资', InvestmentReturnReceived: '投资回报到账', PayrollPaid: '工资发放确认',
  FixedAssetAcquired: '固定资产购置', FixedAssetDepreciationRun: '月度折旧计提', FixedAssetDisposed: '固定资产处置',
  MaterialDefined: '物料建档', WarehouseDefined: '仓库建档', StockReceived: '入库', StockIssued: '出库', StockCounted: '盘点',
  EquipmentRegistered: '设备登记', ProductionOrderCreated: '生产订单下达', ProductionCompleted: '完工入库',
  PurchaseRequested: '采购申请', PurchaseApproved: '采购审批', PurchaseOrderCreated: '采购下单', PurchaseDelivered: '供应商交货',
  PurchaseInspected: '验收入库', PurchasePaymentApproved: '付款审批', PurchasePaid: '采购支付',
  LoanReceived: '借款到账', LoanInterestAccrued: '利息计提', LoanRepaid: '还本付息',
  TaxReturnFiled: '纳税申报', TaxPaid: '税款缴纳', NotifyGroupConfigured: '群通知配置',
  ReportFiled: '举报登记', ReportInvestigated: '调查取证', ReportClosed: '举报办结',
  SupervisionEmailSet: '监管邮箱设置',
  IpRegistered: '产权建档', IpRecordAdded: '产权记录', IpValued: '产权评估', IpCapitalized: '无形资产确认',
  IpAmortizationRun: '无形资产摊销', IpImpaired: '无形资产减值', IpDisposed: '无形资产处置', IpRenewalScan: '产权到期扫描',
  EsopApplied: '持股申请', EsopReviewed: '资格审核', EsopGranted: '股权授予', EsopVested: '期权归属',
  EsopExercised: '期权行权', EsopExited: '持股退出', VirtualDividendDeclared: '虚拟分红宣告', VirtualDividendPaid: '虚拟分红支付',
  DeviceRegistered: '采集设备注册', ScanPacketCreated: '业务包贴码', ScanAccepted: '扫码受理', ScanQuarantined: '扫码异常隔离',
  ScanReviewResolved: '扫码复核', QualityInspected: '质检登记', LogisticsScanned: '物流扫码', SalesScanned: '销售扫码',
  EmployeeShareSubscription: '员工入股', EmployeeShareGranted: '公司分股',
  CompanyInfoChanged: '公司信息变更', OperatorHandover: '操作员移交', TodoCompleted: '待办办结', AccountAdded: '新增成员账号', AccountRoleGranted: '角色授予(入股/邀请决议)',
  ProfileContactUpdated: '个人联系方式更新', ProfileIdentityUpdated: '个人实名/账户资料更新', HandoverStarted: '操作员交接发起', HandoverAccepted: '交接接任确认', HandoverCancelled: '交接撤销', HandoverCompleted: '操作员交接完成',
  EmergencyRequested: '紧急接管申请', EmergencyReviewed: '紧急接管核验', EmergencyCompleted: '紧急接管完成', EmergencyContactUpdated: '紧急联系人变更',
  ArchiveCreated: '人员档案建档', ArchiveContactUpdated: '档案联系方式更新', ArchiveIdentityUpdated: '档案实名相片更新', ArchiveEmploymentUpdated: '档案雇佣信息变更',
  FormTemplateSubmitted: '事件表格模板提交', FormTemplateReviewed: '事件表格模板决议启用',
  SealRegistered: '电子印章登记申请', SealActivated: '电子印章决议启用', SealSuspended: '电子印章停用', SealRevoked: '电子印章撤销',
  SealStamped: '电子盖章留痕', SignatureRecorded: '统一签署留痕', PasskeyRegistered: 'Passkey凭据登记', PasskeyRemoved: 'Passkey凭据移除',
  EvidenceUploaded: '依据上传', SecurityAlert: '安全告警', AccountStatusChanged: '账号启停', LegalEntryAdded: '法务库新增条目',
  AccountActivated: '账号本人激活', LoginPasswordReset: '登录密码重置', OpSecretReset: '操作密码重置', LoginPasswordChanged: '登录密码修改', OpSecretChanged: '操作密码设置/修改', ResetInvited: '重置/激活邀请', ResolutionComment: '议案质询/意见'
};
const RULE_CN = {
  'Charter.Voting': '章程·表决规则', 'Charter.ExitValuation': '章程·退股估值', 'Charter.Dividend': '章程·分红政策',
  'Charter.Inheritance': '章程·股权继承', RoutineAuth: '例行授权额度', 'Payroll.Standard': '工资标准（锁定）',
  'SocialInsurance.City': '城市社保参数', 'Commission.Rate': '提成比例（签单锁定）', 'Partnership.Allocation': '合伙分配比例'
};
const RESKIND_CN = {
  Founding: '设立', CapitalIncrease: '增资', ShareSubscription: '认缴', ShareTransfer: '股权转让', ShareExit: '退股', ExternalInvestment: '对外投资',
  Dividend: '分红', Bonus: '奖金', PayrollChange: '薪酬变更', CommissionChange: '提成变更', RuleChange: '规则变更',
  CharterAmend: '章程修正', ContractSign: '合同签署', Hire: '聘用', Expense: '费用', SalesOrder: '销售订单',
  ModuleSwitch: '模块开关', ModuleAuth: '模块授权', Financing: '融资', ComplianceCheck: '合规检查', Listing: '上市筹备',
  ExternalInvest: '对外投资', DeptSetup: '部门设立', OperatorHandover: '操作员移交', Correction: '更正',
  PeriodClose: '期间结账', EmployeeLeave: '员工离职', CompanyChange: '公司信息变更', ShareholderDeath: '股东离世',
  Guarantee: '担保', General: '一般议案', AccountManage: '账号管理', Donation: '对外捐赠', TaxPolicy: '税务政策生效'
};
const TODO_CN = {
  TaxFiling: '税务申报', BusinessRegistry: '工商变更', SocialInsurance: '参保登记', AnnualAudit: '年度审计（一人公司）',
  OwnerSocialInsurance: '业主社保口径', BranchAccounting: '分支核算口径', Inheritance: '继承处理', ExitPayment: '退股款支付',
  ForcedDividend: '强制分红提示', TaxThreshold: '小微临界预警', PartnerCashAlert: '合伙纳税现金流', SecurityAlert: '安全告警',
  BankException: '流水异常', LaborContract: '补签劳动合同', RelatedReview: '关联交易审查', NonCompetePay: '竞业补偿支付',
  DilutionConfirm: '稀释确认', SeveranceReview: '离职结算复核'
};
const cn = (map, v) => map[v] ? `${map[v]}` : esc(v);
const cnSub = (map, v) => map[v] ? `${map[v]} <code class="hint">${esc(v)}</code>` : esc(v);

// ---------- 登录 / 设立 ----------
async function login() {
  try {
    const j = await api('/api/login', 'POST', { username: $('loginUser').value, password: $('loginPass').value, captchaId: CAP_ID, captchaText: $('capText').value });
    TOKEN = j.token; localStorage.setItem('equi_token', TOKEN);
    await boot();
  } catch (e) { $('authMsg').className = 'msg err'; $('authMsg').textContent = e.message; loadCaptcha(); }
}
let CAP_ID = '';
async function loadCaptcha() {
  try { const j = await (await fetch('/api/captcha')).json(); CAP_ID = j.id; $('capImg').innerHTML = j.svg; $('capText').value = ''; } catch { }
}
// 邀请激活/重置：一次性链接，本人自设密码，操作员不可见
let IV_TOKEN = '', IV_KIND = '';
async function initInvite() {
  const m = location.hash.match(/invite=([a-f0-9]+)/);
  if (!m) return;
  IV_TOKEN = m[1];
  try {
    const j = await (await fetch('/api/invite-info?token=' + IV_TOKEN)).json();
    if (j.error) throw new Error(j.error);
    IV_KIND = j.kind;
    $('authView').style.display = 'none'; const sv1 = document.getElementById('setupView'); if (sv1) sv1.style.display = 'none'; $('inviteView').style.display = 'block';
    $('ivInfo').textContent = `${j.displayName}（${j.role}）· ${j.kind === 'activate' ? '账号激活' : j.kind === 'reset_login' ? '登录密码重置' : '操作密码重置'}：请核对本人身份后自行设置密码，链接一次性有效。`;
    $('ivPass').style.display = j.kind === 'reset_op' ? 'none' : 'block';
    $('ivOp').style.display = j.kind === 'reset_login' ? 'none' : 'block';
  } catch (e) { $('authMsg').className = 'msg err'; $('authMsg').textContent = e.message; }
}
async function acceptInvite() {
  try {
    const j = await api('/api/invite-accept', 'POST', { token: IV_TOKEN, password: $('ivPass').value, opSecret: $('ivOp').value });
    $('ivMsg').className = 'msg ok'; $('ivMsg').textContent = '设置成功（哈希存证，明文不入链）。请返回登录。';
    setTimeout(() => { $('inviteView').style.display = 'none'; $('authView').style.display = 'block'; history.replaceState(null, '', location.pathname); loadCaptcha(); }, 1500);
  } catch (e) { $('ivMsg').className = 'msg err'; $('ivMsg').textContent = e.message; }
}
// ---------- 设立向导（可视化表格） ----------
const ROLES = [['Operator', '授权操作员'], ['BackupOperator', '后备操作员'], ['Chairman', '董事长'], ['Director', '董事'], ['Shareholder', '股东'], ['Supervisor', '监事'], ['Admin', 'IT管理员'], ['Employee', '员工']];
// 设立向导隔离：仅未设立时动态加载 /wizard.js；设立后服务端对该文件永久404（无闪现、无代码可分析）
fetch('/api/setup-status').then(r => r.json()).then(s => {
  if (s.founded) return;
  const entry = document.createElement('div'); entry.id = 'setupEntry';
  entry.innerHTML = '<p class="hint">首次使用请先完成公司设立向导（仅一次，章程条款全体确认后入链固化）。</p><button class="ghost" onclick="showSetup()">公司设立向导</button>';
  $('authView').insertBefore(entry, $('authMsg'));
  const sc = document.createElement('script'); sc.src = '/wizard.js'; document.body.appendChild(sc);
}).catch(() => { });
loadCaptcha(); initInvite(); loadVersion();
// 登录页回车=提交登录（不再触发刷新验证码）
['loginUser', 'loginPass', 'capText'].forEach(id => $(id).addEventListener('keydown', e => { if (e.key === 'Enter') { e.preventDefault(); login(); } }));

// ---------- 主框架 ----------
// ---------- 主框架：一级功能领域常驻顶部，二级横向标签单行滚动 ----------
const NAV_PRIMARY = [
  ['dash', '总览', [['dash', '总览'], ['account', '个人账号']]],
  ['todo', '待办', [['todo', '待办']]],
  ['gov', '企业治理', [['cap', '股权结构'], ['events', '事件流'], ['res', '决议'], ['submit', '操作员录入'], ['rules', '规则库'], ['audit', '审计验真']]],
  ['equity', '股东权益', [['div', '分红'], ['esop', '员工持股']]],
  ['fintax', '财务税务', [['fin', '财务'], ['pay', '薪酬'], ['tax', '税务申报'], ['inv', '发票中心'], ['fund', '资金管理'], ['budget', '预算管理']]],
  ['biz', '经营业务', [['scm', '采购'], ['sales', '销售管理'], ['crm', '客户关系'], ['supply', '供应链'], ['contract', '合同'], ['project', '项目管理']]],
  ['ops', '生产运营', [['erp', '资源总览'], ['prod', '生产管理'], ['stock', '库存管理'], ['quality', '质量管理'], ['logistics', '物流运输'], ['aftersale', '售后服务']]],
  ['asset', '企业资源', [['asset', '企业资产'], ['hr', '人力资源'], ['archives', '档案管理'], ['ip', '知识产权'], ['admin', '行政办公']]],
  ['law', '法律监督', [['legal', '法务库'], ['report', '举报处理']]],
  ['auto', '数据自动化', [['scan', '扫码采集'], ['groups', '群通知'], ['analytics', '报表分析']]],
  ['sys', '系统管理', [['module', '模块开关'], ['org', '组织权限'], ['syssec', '安全数据'], ['seals', '印章与电子签章'], ['group', '集团总览']]],
];
const TABS = [...NAV_PRIMARY.flatMap(p => p[2]), ['quick', '移动快捷']];
// 角色可见菜单：治理身份只浏览+表决，不做日常操作；操作员全量；IT管理员仅账号安全
const ROLE_TABS = {
  Admin: ['account', 'syssec'],
  Chairman: ['dash', 'account', 'quick', 'todo', 'cap', 'events', 'res', 'div', 'esop', 'fin', 'inv', 'contract', 'scm', 'sales', 'ip', 'asset', 'archives', 'analytics', 'audit', 'legal', 'report', 'seals', 'group'],
  Director: ['dash', 'account', 'quick', 'todo', 'cap', 'events', 'res', 'div', 'esop', 'fin', 'inv', 'contract', 'scm', 'sales', 'ip', 'asset', 'archives', 'analytics', 'audit', 'legal', 'report', 'seals', 'group'],
  Shareholder: ['dash', 'account', 'quick', 'todo', 'cap', 'div', 'esop', 'res', 'events', 'archives', 'legal', 'seals', 'group'],
  Supervisor: ['dash', 'account', 'quick', 'todo', 'fin', 'inv', 'events', 'audit', 'cap', 'res', 'report', 'archives', 'legal', 'contract', 'analytics', 'seals', 'group'],
  Employee: ['dash', 'account', 'quick', 'seals'],
  FormerOperator: ['dash', 'account', 'quick', 'events', 'res', 'audit']
};
const visibleTabs = () => { const lim = ROLE_TABS[ME?.role]; return lim ? TABS.filter(t => lim.includes(t[0])) : TABS; };
let curTab = 'dash';
let curPrimary = null;
const primaryOf = t => NAV_PRIMARY.find(p => p[2].some(x => x[0] === t))?.[0] || 'dash';
function subTabsOf(pid) {
  const p = NAV_PRIMARY.find(x => x[0] === pid);
  const lim = ROLE_TABS[ME?.role];
  let tabs = (p ? p[2] : []).filter(t => !lim || lim.includes(t[0]));
  if (pid === 'dash' && matchMedia('(max-width:768px)').matches && (!lim || lim.includes('quick'))) tabs = [...tabs, ['quick', '移动快捷']];
  return tabs;
}
function renderSub(pid) {
  const el = $('subtabs'); const tabs = subTabsOf(pid);
  if (tabs.length < 2) { el.hidden = true; el.innerHTML = ''; return; }
  el.hidden = false;
  el.innerHTML = tabs.map(t => `<button id="sub-${t[0]}" onclick="openTab('${t[0]}')">${t[1]}</button>`).join('');
}
function openPrimary(pid) { const tabs = subTabsOf(pid); openTab(tabs[0][0]); }
async function boot() {
  try { ME = await api('/api/me'); } catch { TOKEN = ''; localStorage.removeItem('equi_token'); return; }
  $('authView').style.display = 'none'; const sv2 = document.getElementById('setupView'); if (sv2) sv2.remove(); $('mainView').style.display = 'block';
  $('userBox').innerHTML = `<b>${esc(ME.userId)}</b> · ${esc(ME.role)} ${ME.frozen ? '<span class="tag err">已冻结</span>' : ''} <button class="ghost" onclick="logout()">退出</button>`;
  $('tabs').innerHTML = NAV_PRIMARY.map(p => [p[0], p[1], p[2].filter(t => { const lim = ROLE_TABS[ME.role]; return !lim || lim.includes(t[0]); })]).filter(p => p[2].length).map(p => `<button id="prim-${p[0]}" onclick="openPrimary('${p[0]}')">${p[1]}</button>`).join('');
  openTab(matchMedia('(max-width:768px)').matches ? 'quick' : 'dash');
}
function logout() { TOKEN = ''; localStorage.removeItem('equi_token'); location.reload(); }
// 1.7.2 空闲自动退出：30分钟无操作清会话回登录页（服务端同步失效，刷新不恢复）
const IDLE_MS = 30 * 60 * 1000;
let lastAct = Date.now();
['click', 'keydown', 'touchstart', 'wheel'].forEach(ev => window.addEventListener(ev, () => { lastAct = Date.now(); }, { passive: true }));
setInterval(() => { if (TOKEN && Date.now() - lastAct > IDLE_MS) idleOut('30分钟无操作已自动退出，请重新登录。'); }, 30000);
function idleOut(msg) {
  TOKEN = ''; localStorage.removeItem('equi_token'); ME = null;
  $('mainView').style.display = 'none'; $('authView').style.display = 'block';
  $('authMsg').className = 'msg err'; $('authMsg').textContent = msg;
}
async function openTab(t) {
  curTab = t;
  const pid = primaryOf(t);
  if (pid !== curPrimary) { curPrimary = pid; renderSub(pid); }
  document.querySelectorAll('#tabs button,#subtabs button').forEach(b => b.classList.remove('on'));
  $('prim-' + pid)?.classList.add('on');
  const sb = $('sub-' + t); if (sb) { sb.classList.add('on'); sb.scrollIntoView({ inline: 'nearest', block: 'nearest' }); }
  $('tabBody').innerHTML = '<p class="hint">加载中…</p>';
  try { await RENDER[t](); } catch (e) { $('tabBody').innerHTML = `<div class="msg err">${esc(e.message)}</div>`; }
  if (BIZ_EXTRA[t]) { try { $('tabBody').insertAdjacentHTML('beforeend', await bizSection(BIZ_EXTRA[t], '本菜单补充台账')); } catch (e) { } }
}

const RENDER = {
  async quick() {
    // 移动快捷页：紧急场景"看+表决+办结+工资条"，复杂录入回电脑端
    const d = await api('/api/dashboard');
    const rs = await api('/api/resolutions');
    const ts = await api('/api/todos');
    let h = `<h2>移动快捷（紧急查看与操作）</h2>
    <div class="cards">
      <div class="card"><div class="v">${money(d.bankBalance)}</div><div class="k">银行账面</div></div>
      <div class="card"><div class="v">${d.openTodos}</div><div class="k">未结待办</div></div>
      <div class="card"><div class="v">${d.eventCount}</div><div class="k">链上事件</div></div>
    </div><h3>决议表决</h3>`;
    const canVote = ME.partyId || ['Chairman', 'Director', 'Supervisor'].includes(ME.role);
    const pending = rs.filter(r => !r.passed);
    h += canVote
      ? (pending.length ? pending.map(r => `<div class="panel m-card"><span><b>${esc(r.resolution_no)}</b> ${esc(r.title)} <span class="tag dim">${cn(RESKIND_CN, r.kind)}</span></span><span class="row"><button onclick="quickVote('${esc(r.resolution_no)}',true)">赞成</button><button class="warn" onclick="quickVote('${esc(r.resolution_no)}',false)">反对</button></span></div>`).join('') : '<p class="hint">暂无待表决议案。</p>')
      : '<p class="hint">当前身份无表决权（股东或兼任股东才可表决）。</p>';
    h += '<h3>待办办结</h3>' + (ts.filter(t => t.status === 'Open').map(t => `<div class="panel m-card"><span><b>${cn(TODO_CN, t.kind)}</b> ${esc(t.title)}</span>${ME.role === 'Operator' ? `<button class="ghost" onclick="showDoneTodo('${esc(t.todo_id)}')">上传依据并办结</button>` : ''}</div>`).join('') || '<p class="hint">无未结待办。</p>');
    h += '<h3>工资条（最近）</h3><div id="qPayslip"></div><p class="hint">完整账表/录入请在电脑端打开；本页为手机平板紧急通道。</p>';
    $('tabBody').innerHTML = h;
    const ns = await api('/api/notifications');
    const slips = ns.filter(n => n.summary?.kind === 'Payslip');
    $('qPayslip').innerHTML = slips.length ? slips.slice(0, 6).map(n => `<div class="panel m-card"><span><b>${esc(n.summary.period || '')}</b> · ${esc(n.summary.employeeId || n.summary.name || '')}</span><button class="ghost" onclick='showJson(${esc(JSON.stringify(n.summary))})'>查看工资条</button></div>`).join('') : '<p class="hint">暂无工资条通知（发薪后自动生成）。</p>';
  },
  async dash() {
    const d = await api('/api/dashboard');
    const c = d.company || {};
    if (c.name) $('brandName').textContent = c.name;
    const st = await fetch('/api/setup-status').then(r => r.json()).catch(() => ({}));
    const resetBtn = (ME.role === 'Operator' && st.graceWindow)
      ? `<div class="panel"><b>设立冷静期（一个月内）</b><p class="hint">冷静期不提供"清空重来"：企业数据/决议/事件流/合同永久保留。资料更正走「个人账号」或更正决议；更换操作员走「组织权限→操作员交接」；操作员失联/重病/失能/去世走「紧急接管」。</p></div>` : '';
    $('tabBody').innerHTML = `<h2>${esc(c.name || '')} <span class="tag ok">${esc(c.company_type || '')}</span></h2>
    <div class="cards">
      <div class="card"><div class="v">${money(c.registered_capital)}</div><div class="k">注册资本</div></div>
      <div class="card"><div class="v">${money(d.bankBalance)}</div><div class="k">银行账面余额</div></div>
      <div class="card"><div class="v">${d.eventCount}</div><div class="k">链上事件数</div></div>
      <div class="card"><div class="v">${d.capVersion}</div><div class="k">股权结构版本</div></div>
      <div class="card"><div class="v">${d.openTodos}</div><div class="k">未结待办</div></div>
    </div>
    <h3>利润推导单（最新）</h3><div id="profitBox"></div>
    <h3>工作群推送（最近）</h3><div id="notifBox"></div>` + resetBtn;
    const calcs = await api('/api/calcs?kind=ProfitDerivation');
    $('profitBox').innerHTML = calcs.length ? derivHtml(calcs[0]) : '<p class="hint">暂无经营数据</p>';
    const ns = await api('/api/notifications');
    $('notifBox').innerHTML = table([['id', '#'], ['channel', '通道'], ['push_status', '推送'], ['summary', '摘要']], ns.slice(0, 8),
      { push_status: v => tag(v, { Sent: 'ok', Logged: 'dim', Failed: 'err', Pending: 'warn' }), summary: v => `<span class="hint">${esc(EVENT_CN[v.eventType] || v.eventType || v.kind || '')} · ${esc(v.actor ?? v.employeeId ?? '')} · ${v.resolutionNo ? '决议 ' + esc(v.resolutionNo) : (v.kind === 'Payslip' ? '工资条 ' + esc(v.period) : '例行/执行')}</span>` });
  },
  async cap() {
    const d = await api('/api/cap');
    let pl = []; try { pl = (await bizRows('equity_pledge')).filter(r => r.status !== '已完成' && r.status !== '已关闭'); } catch { }
    $('tabBody').innerHTML = '<h2>股权结构表（Cap Table · 最新版本） <button class="ghost" onclick="printReport(\'股权结构表\')">导出本页 PDF</button></h2>' +
      (pl.length ? `<div class="panel"><h3>⚠ 未解除的质押/冻结/限制（${pl.length} 条）</h3>` + table([['record_id', '记录'], ['title', '事项'], ['data', '详情'], ['status', '状态']], pl, { data: v => human(v) }) + `<p class="hint">上述股东在解除前<b>禁止转让/退股</b>（系统硬闸自动拦截）。办理解除登记后，在本页底部「质押/冻结/限制」台账把记录置为“已完成”即自动恢复。</p></div>` : '') +
      table([['party_id', '股东'], ['name', '姓名'], ['subscribed', '认缴'], ['paid_in', '实缴'], ['ratio', '持股比例'], ['voting_ratio', '表决权'], ['status', '状态']],
        d.positions, { subscribed: money, paid_in: money, ratio: v => (v * 100).toFixed(4) + '%', voting_ratio: v => (v * 100).toFixed(4) + '%', status: v => tag(v, { Normal: 'ok', Deceased: 'warn', Exited: 'dim', Frozen: 'err' }) }) +
      '<h3>历史版本（永远按当时版本可复算）</h3>' + table([['version', '版本'], ['effective_at', '生效时间'], ['source_event_id', '源事件']], d.versions);
  },
  async res() {
    const rs = await api('/api/resolutions');
    const canVote = ME.partyId || ['Chairman', 'Director', 'Supervisor'].includes(ME.role);
    $('tabBody').innerHTML = '<h2>决议与表决（股东会/董事会/监事会三套主体）</h2>' +
      (canVote ? `<div class="panel"><h3>实名表决（股东会按章程股权权重；董事会/监事会一人一票；利益相关自动回避）</h3><div class="row"><input id="voteNo" placeholder="议案编号"><select id="voteApprove"><option value="true">赞成</option><option value="false">反对</option><option value="abstain">弃权</option></select><button onclick="vote()">表决入链</button></div><div id="voteMsg" class="msg"></div></div>` : '') +
      table([['resolution_no', '编号'], ['title', '事项'], ['body', '决策机构'], ['kind', '类型'], ['passed', '通过'], ['consumed', '已执行'], ['params', '固化参数'], ['votes', '表决记录'], ['comments', '质询/意见']], rs,
        { body: v => BODY_CN[v] || v, kind: v => cnSub(RESKIND_CN, v), passed: v => tag(v ? '通过' : '未通过', { 通过: 'ok', 未通过: 'warn' }), consumed: v => v ? '是' : '否', comments: v => (v && v.length) ? human(v) : '' });
    $('tabBody').innerHTML += `<div class="panel"><h3>质询/意见（监事列席任何议案可质询，不表决）</h3><div class="row"><input id="rcNo" placeholder="议案编号"><input id="rcText" placeholder="质询或意见内容" style="flex:1"><button onclick="commentRes()">提交留痕</button></div><p id="rcMsg" class="msg"></p></div>`;
  },
  async rules() {
    const rs = await api('/api/rules');
    $('tabBody').innerHTML = '<h2>规则库（版本化 · 前置固化 · 旧版本永久封存）</h2>' +
      table([['rule_id', '规则'], ['version', '版本'], ['kind', '类型'], ['subject', '对象'], ['params', '参数'], ['effective_from', '生效'], ['status', '状态'], ['resolution_no', '决议依据']], rs,
        { kind: v => cnSub(RULE_CN, v), status: v => tag(v, { Active: 'ok', Superseded: 'dim' }) });
  },
  async div() {
    const ds = await api('/api/dividends');
    $('tabBody').innerHTML = '<h2>分红方案（引擎自动生成候选稿，人工只能决议）</h2>' +
      table([['plan_id', '方案'], ['fiscal_year', '年度'], ['distributable', '可分配利润'], ['reserve_extracted', '提取公积金'], ['status', '状态'], ['allocations', '分配明细']], ds,
        { distributable: money, reserve_extracted: money, status: v => tag(v, { Candidate: 'warn', Approved: 'ok', Paid: 'ok', Superseded: 'dim' }), allocations: v => table([['partyId', '股东'], ['ratio', '比例'], ['gross', '税前'], ['iit', '代扣个税'], ['net', '实付'], ['suspended', '挂账']], v, { ratio: x => (x * 100).toFixed(2) + '%', gross: money, iit: money, net: money, suspended: x => x ? '专户挂账' : '' }) });
    const cs = await api('/api/calcs?kind=DividendIIT');
    $('tabBody').innerHTML += '<h3>股息红利个税推导单</h3>' + cs.map(derivHtml).join('');
  },
  async pay() {
    const d = await api('/api/payroll');
    const emps = await api('/api/employees');
    const BANK = {}; emps.forEach(e => { BANK[e.employee_id] = (e.profile || {}).bankAccount || ''; });
    let h = '<h2>薪酬（工资标准锁定 · 奖金是事件 · 股东与员工身份分账） <button class="ghost" onclick="printReport(\'薪酬报表\')">导出本页 PDF</button></h2>';
    if (d.detail) h += table([['employee_id', '员工'], ['period', '期间'], ['gross', '应发'], ['si_personal', '个人社保'], ['iit', '个税'], ['net', '实发'], ['bankAccount', '收款账号'], ['derivation', '推导单']],
      d.lines.map(l => Object.assign({}, l, { bankAccount: BANK[l.employee_id] || '待补' })),
      { gross: money, si_personal: money, iit: money, net: money, derivation: v => `<button class="ghost" onclick='showJson(${esc(JSON.stringify(v))})'>展开</button>` });
    else h += '<p class="hint">薪酬明细密级=受限：股东视图仅展示汇总。</p>' + table([['period', '期间'], ['totals', '汇总']], d.runs);
    if (d.runs?.length) {
      h += '<h3>发放闭环（银行代发：自动算薪→代发文件→回单确认入链）</h3>' + d.runs.map(r => `<div class="panel m-card">
        <span><b>${esc(r.period)}</b> ${tag(r.status === 'Paid' ? '已发放' : '待发放', { 已发放: 'ok', 待发放: 'warn' })} ${r.auto ? '<span class="tag dim">月底自动算薪</span>' : ''} 实发合计 ${money(r.totals?.net)}</span>
        <span class="row">${ME.role === 'Operator' ? `<button class="ghost" onclick="downloadBatch('${esc(r.period)}')">下载银行代发文件</button>` : ''}${ME.role === 'Operator' && r.status === 'Calculated' ? `<button onclick="showPayPaid('${esc(r.period)}',${r.totals?.net ?? 0})">上传回单确认发放</button>` : ''}${r.status === 'Paid' ? `<span class="hint">回单 ${esc((r.receipt_hash || '').slice(0, 16))}…</span>` : ''}</span>
      </div>`).join('');
    }
    const SAL = { Fixed: '固定工资', BasePlusCommission: '底薪+提成' };
    h += '<h3>员工档案（入职资料 · 薪酬结构 · 社保与发放状态）</h3>' + table([['employee_id', '编号'], ['name', '姓名'], ['gender', '性别'], ['age', '年龄'], ['department', '部门'], ['position', '岗位'], ['skills', '技能'], ['salaryType', '薪酬结构'], ['baseSalary', '底薪'], ['siStatus', '社保状态'], ['last_paid_period', '最近发薪期间'], ['hire_date', '入职'], ['leave_date', '离职'], ['is_shareholder', '股东兼任']],
      emps.map(e => Object.assign({}, e, e.profile || {})),
      { salaryType: v => SAL[v] || esc(v ?? ''), baseSalary: money, siStatus: v => v ? tag(v, { 已参保: 'ok', 办理中: 'warn', 未参保: 'err' }) : '<span class="tag warn">待登记</span>', last_paid_period: v => v || '未发放', is_shareholder: v => v ? '是（双身份分账）' : '' });
    $('tabBody').innerHTML = h;
  },
  async fin() {
    const p = ($('finPeriod') && $('finPeriod').value) || new Date().toISOString().slice(0, 7);
    const [vo, rp, tb, ap, tx, tr, dn, tp, an, prof, cal] = await Promise.all([
      api('/api/vouchers?period=' + encodeURIComponent(p)), api('/api/reports?period=' + encodeURIComponent(p)),
      api('/api/trial-balance?period=' + encodeURIComponent(p)), api('/api/arap'),
      api('/api/tax-return?period=' + encodeURIComponent(p)), api('/api/tax-returns'), api('/api/donations'),
      api('/api/tax-policies'), api('/api/analytics'), api('/api/tax-profile'), api('/api/compliance-calendar')]);
    const bs = rp.balanceSheet, inc = rp.income, cf = rp.cashFlow;
    const balTable = (arr) => table([['code', '科目码'], ['name', '科目'], ['balance', '余额']], arr, { balance: money });
    let h = `<h2>财务会计（科目·凭证·报表·往来）</h2>
    <div class="row"><input id="finPeriod" value="${esc(p)}" placeholder="YYYY-MM" style="width:110px"><button onclick="openTab('fin')">查询</button>
    <button class="ghost" onclick="printReport('财务报表（${esc(p)}）')">导出报表 PDF</button>
    <span class="hint">凭证=账本按源事件归集（不重复建账）；三表=科目聚合；与治理事件链同源、可逐笔追溯。导出=打开打印视图，选“另存为 PDF”即可。</span></div>
    <p class="hint">三张表怎么看：<b>资产负债表</b>=公司现在有多少家底（资产）、欠多少（负债）、股东剩多少（权益），三者必须相等；<b>利润表</b>=这段时间赚了多少（收入−费用=净利）；<b>现金流量表</b>=钱实际进出多少（利润≠现金，赊销有利润没现金）。数字不平会标红，先查“流水异常/试算平衡”待办再结账。</p>
    <h3>经营趋势与预警（最近 12 期）</h3>
    ${table([['period', '期间'], ['rev', '收入'], ['exp', '费用'], ['net', '净利']], an.series, { rev: money, exp: money, net: money })}
    <p>${an.alerts.map(a => `<span class="tag ${a.level === 'ok' ? 'ok' : 'warn'}">${esc(a.kind)}</span> ${esc(a.msg)}`).join('<br>')}</p>
    <h3>资产负债表（截至 ${esc(p)}） ${tag(bs.balanced ? '资产=负债+权益' : '不平衡！', { '资产=负债+权益': 'ok', '不平衡！': 'err' })}</h3>
    <div class="grid2"><div><h4>资产 ${money(bs.totalAssets)}</h4>${balTable(bs.assets)}</div><div><h4>负债 ${money(bs.totalLiabilities)}</h4>${balTable(bs.liabilities)}</div></div>
    <h4>权益 ${money(bs.totalEquity)}</h4>${balTable(bs.equity)}
    <h3>利润表（本期 / 本年累计）</h3>
    <div class="grid2"><div><h4>本期净利 ${money(inc.period.netProfit)}</h4>${balTable(inc.period.revenue)}${balTable(inc.period.expenses)}</div>
    <div><h4>本年累计净利 ${money(inc.ytd.netProfit)}</h4><p class="hint">收入 ${money(inc.ytd.totalRevenue)} · 费用 ${money(inc.ytd.totalExpense)}</p></div></div>
    <h3>现金流量表（本期）</h3>
    ${table([['k', '活动'], ['inflow', '流入'], ['outflow', '流出'], ['net', '净额']],
      [['operating', '经营'], ['investing', '投资'], ['financing', '筹资']].map(x => Object.assign({ k: x[1] }, cf[x[0]])),
      { inflow: money, outflow: money, net: money })}
    <p class="hint">现金净增加 ${money(cf.netIncrease)}（与银行/现金科目本期发生勾稽）</p>
    <h3>科目余额表</h3>
    ${table([['code', '科目码'], ['name', '科目'], ['periodDebit', '本期借方'], ['periodCredit', '本期贷方'], ['balance', '累计余额']], tb,
      { periodDebit: money, periodCredit: money, balance: money })}
    <h3>记账凭证（${vo.length} 张）</h3>
    ${vo.map(v => `<div class="panel m-card"><b>${esc(v.voucherNo)}</b> ${tag(EVENT_CN[v.type] || v.type, {})} ${v.resolutionNo ? '<span class="tag dim">决议 ' + esc(v.resolutionNo) + '</span>' : ''} ${tag(v.balanced ? '借贷平衡' : '不平衡！', { 借贷平衡: 'ok', '不平衡！': 'err' })}
      ${table([['code', '科目码'], ['name', '科目'], ['debit', '借方'], ['credit', '贷方'], ['memo', '摘要']], v.lines, { debit: money, credit: money })}
      <span class="hint">合计 借 ${money(v.totalDebit)} / 贷 ${money(v.totalCredit)} · 依据：${(v.evidence || []).map(esc).join('、') || '无附件'}</span></div>`).join('')}
    <h3>应收应付台账</h3>
    <h4>应收（账龄）</h4>${table([['orderId', '订单'], ['customer', '客户'], ['balance', '未收'], ['aging', '账龄']], ap.receivables, { balance: money })}
    <h4>应付</h4>${table([['kind', '类别'], ['ref', '引用'], ['amount', '金额']], ap.payables, { amount: money })}
    <h4>客户往来汇总（未收合计）</h4>${table([['customer', '客户'], ['orders', '未结订单数'], ['balance', '未收合计']], ap.customers || [], { balance: money })}
    <h4>供应商往来汇总（按采购单）</h4>${table([['poNo', '采购单'], ['supplier', '供应商'], ['value', '含税应付'], ['paid', '已付'], ['balance', '未付'], ['status', '状态']], ap.suppliers || [], { value: money, paid: money, balance: money })}
    <p class="hint">客户/供应商汇总与上面账龄、应付同源：应收=订单确认−回款核销；应付=验收合格含税−已付。回款超订单金额、付款超未付应付都会被系统拒绝；多收/预付须另立订单或决议载明。</p>`;
    h += `<h3>纳税申报草稿（${esc(p)}，账本自动归集）</h3>` + table([['kind', '税种'], ['payable', '应纳税额']],
      [{ kind: '增值税', payable: tx.vat.payable }, { kind: '附加税费', payable: tx.surcharge.payable }, { kind: '企业所得税（标准税率草稿）', payable: tx.cit.payable }, { kind: '个税代扣', payable: tx.iit.payable }], { payable: money })
      + `<p class="hint">增值税：${tx.vat.vatType === 'General' ? '一般纳税人＝销项−进项（验收暂估，发票确认闸接入后以已确认发票为准）；期末留抵 ' + money(tx.vat.endingCredit) + ' 元结转下期' : '小规模＝月销售额≤10万免征、超按1%（2027底前）'}；销项 ${money(tx.vat.output)} − 进项 ${money(tx.vat.input)}。附加税费＝城建税（${esc(tx.surcharge.zoneName)}档）＋教育费附加3%＋地方教育附加2%${tx.surcharge.half ? '，六税两费减半' : ''}${tx.surcharge.policyOverride ? '（政策管道生效版本整体覆盖）' : ''}；所得税=（年度累计利润 ${money(tx.cit.profit)}−公益捐赠扣除 ${money(tx.cit.donationDeduction)}）×政策税率；个税=工资代扣合计。申报走 TaxFiling 决议（TaxReturnFiled），缴纳走 TaxPaid。</p>`
      + (tx.surcharge.rows && tx.surcharge.rows.length ? `<details><summary>附加税费推导单（地区引擎）</summary>${table([['Step', '步骤'], ['Formula', '算式'], ['Value', '金额'], ['Policy', '依据']], tx.surcharge.rows, { Value: money })}</details>` : '')
      + `<h3>税务与登记档案（营业执照口径）</h3>`
      + (prof.founded === false ? '<p class="hint">公司尚未设立。</p>' : `<div class="panel m-card"><p>纳税人身份：<b>${esc(prof.vatTypeName)}</b>（${esc(prof.vatPeriodName || '')}） · 所在地：${esc(prof.region_province || '未填')}${esc(prof.region_city || '')}（${esc(prof.zoneName)}，城建税 ${Math.round(prof.urbanRate * 100)}%） · 开票额度：${money(prof.invoice_quota)} · 会计准则：${prof.accounting_standard === 'Enterprise' ? '企业会计准则' : '小企业会计准则'} · 成立日期：${(prof.established_date || '').slice(0, 10) || '未填'} · 出资期限：${(prof.contribution_deadline || '').slice(0, 10) || '未填'} · 登记联络员：${esc(prof.registration_liaison || '未填')}</p>
        <div class="row"><select id="tpVat"><option value="">身份不变</option><option value="SmallScale">小规模纳税人</option><option value="General">一般纳税人</option></select>
        <select id="tpPeriod"><option value="">申报期不变</option><option value="Month">按月</option><option value="Quarter">按季</option></select>
        <select id="tpZone"><option value="">地区档不变</option><option value="Urban">市区7%</option><option value="CountyTown">县城·镇5%</option><option value="Other">其他1%</option></select>
        <input id="tpProv" placeholder="省（营业执照）" style="width:110px"><input id="tpCity" placeholder="市/县" style="width:90px">
        <input id="tpQuota" type="number" placeholder="月开票额度" style="width:110px"><input id="tpEst" placeholder="成立日期YYYY-MM-DD" style="width:150px"><input id="tpCd" placeholder="出资期限YYYY-MM-DD" style="width:150px">
        <button onclick="saveTaxProfile()">保存登记变更</button></div>
        <span class="hint">变更走「税务登记 CompanyTaxProfileSet」事件入链留痕；地区档决定城建税税率，身份决定增值税算法（小规模销售额口径 / 一般纳税人销项进项留抵）。</span></div>`)
      + (tx.vat.vatType === 'General' ? `<div class="panel m-card"><b>留抵退税资格测算（2025年第7号）</b>
        <div class="row"><select id="crIndustry"><option value="Manufacturing">制造业等4行业</option><option value="RealEstate">房地产开发</option><option value="Other" selected>其他行业</option></select>
        <select id="crGrade"><option value="A">信用A级</option><option value="B" selected>信用B级</option><option value="M">M级</option><option value="C">C级</option></select>
        <select id="crSix"><option value="0">未连续6个月增量</option><option value="1">连续6个月增量&gt;0</option></select>
        <input id="crBase" type="number" placeholder="2019年3月底留抵" style="width:150px">
        <button onclick="estimateCreditRefund('${esc(p)}')">测算可退留抵</button></div>
        <div id="crResult"></div>
        <span class="hint">期末留抵取自本期结算台账；增量＝期末留抵−2019年3月底留抵。测算仅供参考，申请须决议＋税务机关办理；36个月无骗退虚开偷税记录等条件由企业自我声明并入链。</span></div>` : '')
      + `<h3>合规日历（法定期限自动提醒）</h3>`
      + (cal.founded === false ? '' : `<div class="row"><button onclick="runComplianceCalendar()">运行合规日历（生成到期待办）</button>${tx.vat.vatType === 'General' ? `<button class="ghost" onclick="runVatGeneral('${esc(p)}')">一般纳税人 ${esc(p)} 期结算（销项−进项−留抵）</button>` : ''}</div>`
        + table([['Title', '事项'], ['due', '截止'], ['Level', '紧迫度'], ['Basis', '依据']], cal.items || [], { Level: v => tag({ Urgent: '紧急', Soon: '临近', Overdue: '已逾期', Normal: '常规', Watch: '观察' }[v] || v, { 紧急: 'err', 已逾期: 'err', 临近: 'warn', 常规: 'ok', 观察: 'dim' }) })
        + `<p class="hint">日历按公司类型/纳税人身份/成立日期/出资期限/歇业状态自动推算：月度申报15日、工商年报6月30日、所得税汇算5月31日、经营所得汇算3月31日、出资5年硬闸与存量过渡期2027-06-30、受益所有人备案、政策悬崖2027-12-31等。运行后生成带截止日的待办，办结上传凭据闭环。</p>`
        + (cal.todos && cal.todos.length ? `<h4>已生成的期限待办</h4>` + table([['title', '待办'], ['due_at', '截止'], ['status', '状态']], cal.todos, { due_at: v => (v || '').slice(0, 10), status: v => tag(v === 'Done' ? '已办结' : '待办', { 已办结: 'ok', 待办: 'warn' }) }) : ''))
      + `<h3>已申报/已缴纳</h3>` + table([['period', '期间'], ['kind', '税种'], ['amount', '金额'], ['status', '状态']], tr, { amount: money })
      + `<h3>对外捐赠台账（${dn.length} 笔）</h3>` + table([['donation_id', '编号'], ['recipient', '受赠方'], ['channel', '渠道'], ['amount', '金额'], ['donated_on', '日期'], ['receipt_no', '票据号'], ['deductible', '税前扣除']], dn, { amount: money, donated_on: v => (v || '').slice(0, 10), channel: v => ({ PublicWelfareOrg: '公益性社会组织', Government: '政府机关', Direct: '直接捐赠' }[v] || v), deductible: v => v ? tag('可扣除', 'ok') : tag('不可扣除', 'warn') })
      + `<p class="hint">捐赠抵的是<b>企业所得税</b>：经由公益性社会组织或县级以上政府机关的公益性捐赠、取得合规票据的，在年度利润总额 12% 以内扣除，超额结转以后三年（先扣当年、再扣结转）；直接捐赠或无合规票据不得扣除。本年限额 ${money(tx.cit.donation?.cap)}、符合口径捐赠 ${money(tx.cit.donation?.eligibleThisYear)}、本年扣除 ${money(tx.cit.donation?.deducted)}、结转余额 ${money(tx.cit.donation?.carryforward)}。流程：先录「对外捐赠 Donation」决议 → 操作员提交「对外捐赠」事件（附票据依据）→ 账入营业外支出、所得税草稿自动调减。</p>`
      + `<h3>税务政策版本管道（${tp.length} 条）</h3>` + table([['policy_id', '编号'], ['kind', '类别'], ['title', '标题'], ['version', '版本'], ['status', '状态'], ['effective_from', '生效日'], ['source_url', '来源']], tp, { kind: v => ({ CIT: '企业所得税', Surcharge: '附加税费' }[v] || v), status: v => tag({ Draft: '草稿待审核', Active: '生效', Superseded: '已替代' }[v] || v, { 草稿待审核: 'warn', 生效: 'ok', 已替代: 'dim' }), effective_from: v => (v || '').slice(0, 10) })
      + `<p class="hint">管道：抓取录入（原文标题+链接+参数草稿）→ 三会「税务政策 TaxPolicy」决议人工审核 → 操作员提交生效（版本号自增、同类旧版自动替代）→ 所得税/附加草稿自动引用生效版本税率；未配置用标准默认。政策原文与审核决议永久入链可追溯。</p>`;
    $('tabBody').innerHTML = h;
  },
  async erp() {
    const [assets, stock, eq, prod, plan] = await Promise.all([api('/api/assets'), api('/api/stock'), api('/api/equipment'), api('/api/production'), api('/api/resource-plan')]);
    let h = `<h2>企业资源（第四体系）</h2><p class="muted">固资卡片+按月自动折旧 · 物料/库存/仓储（移动加权）· 设备/生产订单 · MRP 净需求与设备负荷。入库/出库/领料/完工一次提交同时落资源账+会计分录+治理留痕；折旧由系统月底自动计提（EQUI_DEPR_AUTO=0 可关）。</p>
    <h3>固定资产卡片</h3>` + table([['assetId', '资产'], ['name', '名称'], ['cost', '原值'], ['accumulated', '累计折旧'], ['net', '净值'], ['lifeMonths', '折旧月数'], ['department', '部门'], ['status', '状态']], assets, { cost: money, accumulated: money, net: money });
    h += `<h3>库存余额（低于安全库存标⚠）</h3>` + table([['materialId', '物料'], ['name', '名称'], ['warehouse', '仓库'], ['qty', '数量'], ['avgCost', '均价'], ['value', '金额'], ['safetyStock', '安全库存'], ['belowSafety', '低于安全']], stock.balances, { avgCost: money, value: money, belowSafety: v => v ? '⚠ 是' : '' });
    h += `<h3>最近出入库/盘点流水</h3>` + table([['moveId', '流水'], ['materialId', '物料'], ['warehouse', '仓库'], ['direction', '方向'], ['qty', '数量'], ['amount', '金额'], ['memo', '摘要']], stock.moves, { amount: money });
    h += `<h3>设备</h3>` + table([['equipId', '设备'], ['name', '名称'], ['type', '类型'], ['location', '位置'], ['status', '状态'], ['capacityPerDay', '日产能'], ['linkedAssetId', '关联资产']], eq);
    h += `<h3>生产订单</h3>` + table([['orderNo', '订单'], ['product', '产品'], ['qty', '计划'], ['completed', '完工'], ['equipmentId', '设备'], ['status', '状态']], prod);
    h += `<h3>资源计划（MRP 净需求）</h3>` + table([['materialId', '物料'], ['name', '名称'], ['gross', '毛需求'], ['onHand', '在库'], ['net', '净需求'], ['suggestPurchase', '建议采购']], plan.materialRequirements);
    h += `<h3>设备负荷</h3>` + table([['equipId', '设备'], ['name', '名称'], ['openQty', '待产数量'], ['capacityPerDay', '日产能'], ['estimatedDays', '预计天数']], plan.equipmentLoad);
    $('tabBody').innerHTML = h;
  },
  async scm() {
    const [pu, ln] = await Promise.all([api('/api/purchase'), api('/api/loans')]);
    let h = `<h2>采购全链路（八步贯通）</h2><p class="muted">申请→审批决议→下单→交货→验收入库（自动库存+应付+进项税）→付款审批决议→支付（银行回单留痕）。未批准不得下单、未验收不得付款、超付/重复支付被守卫拦截。</p>
    <h3>采购申请</h3>` + table([['req_no', '申请'], ['department', '部门'], ['status', '状态'], ['reason', '事由']], pu.requests);
    h += `<h3>采购订单</h3>` + table([['po_no', '订单'], ['req_no', '申请'], ['supplier', '供应商'], ['status', '状态'], ['paid_amount', '已付']], pu.orders, { paid_amount: money });
    h += `<h3>交货单</h3>` + table([['delivery_no', '交货单'], ['po_no', '订单'], ['delivered_date', '交货日期']], pu.deliveries);
    h += `<h3>验收单</h3>` + table([['inspection_no', '验收'], ['po_no', '订单'], ['inspector', '验收人'], ['accepted', '合格'], ['rejected', '拒收']], pu.inspections);
    h += `<h3>支付记录</h3>` + table([['pay_id', '支付'], ['po_no', '订单'], ['amount', '金额'], ['receipt_hash', '回单哈希']], pu.payments, { amount: money });
    h += `<h2>借款与还本付息</h2><p class="muted">借款到账走 Loan 决议（筹资现金流+负债同步）；利息按月计提=剩余本金×年利率÷12（守卫校验一致）；还本付息走 LoanRepayment 决议，结清自动关闭。</p>` + table([['loan_id', '借款'], ['lender', '债权人'], ['principal', '本金'], ['annual_rate', '年利率'], ['term_months', '期数'], ['outstanding_principal', '剩余本金'], ['accrued_interest', '计提未付利息'], ['paid_interest', '已付利息'], ['status', '状态']], ln.loans, { principal: money, outstanding_principal: money, accrued_interest: money, paid_interest: money });
    h += `<h3>利息计提明细</h3>` + table([['loan_id', '借款'], ['period', '期间'], ['amount', '利息']], ln.interest, { amount: money });
    $('tabBody').innerHTML = h;
  },
  async groups() {
    const [g, logs] = await Promise.all([api('/api/notify-groups'), api('/api/notify-logs')]);
    const KC = { company: '公司群', board: '董事会群', shareholder: '股东群', supervisor: '监事群', department: '部门群', staff: '员工群' };
    let h = `<h2>群通知治理</h2><p class="msg warn">${esc(g.warning)}</p>
    <p class="muted">每群独立设置：未绑定事件不推送（默认拒绝）；同一事件按群类型生成不同模板；发送前系统强制数据分级+字段过滤+接收范围检查；高敏感（工资账本/个人薪酬/股权转让对价/涉密合同）仅推摘要+授权系统内查看。<b>群设置由操作员直接完成，无需决议。</b>出口为企业微信/钉钉/飞书群机器人 webhook（三平台接口已实现），不自建群聊。</p>
    <h3>监管邮箱（操作员设置·各群介绍展示）</h3>
    <div class="row"><input id="grpEmail" placeholder="supervision@company.com" value="${esc(g.supervisionEmail || '')}"><button onclick="setSupEmail()">保存监管邮箱</button></div>
    <p class="hint">监管邮箱由多个高层共同监督登录；举报走邮箱而非系统自助通道；邮箱地址展示在每个群的介绍里。</p>
    <h3>群组与绑定（操作员直设）</h3>` + table([['groupId', '群'], ['name', '名称'], ['kind', '类型'], ['platform', '平台'], ['department', '部门'], ['enabled', '启用'], ['webhookMasked', 'Webhook(掩码)'], ['bindings', '绑定事件'], ['intro', '群介绍(含监管邮箱)']], g.groups, { enabled: v => v ? '是' : '否', kind: v => KC[v] || v, bindings: v => (v || []).map(x => EVENT_CN[x] || x).join('、') });
    h += `<div class="card"><h4>新增/修改群（操作员·免决议）</h4>
    <div class="row"><input id="ngId" placeholder="群ID G-COMPANY"><input id="ngName" placeholder="群名称"><select id="ngKind">${Object.entries(KC).map(([k, v]) => `<option value="${k}">${v}</option>`).join('')}</select><input id="ngDept" placeholder="部门(部门群填)"></div>
    <div class="row"><input id="ngHook" placeholder="https://qyapi.weixin.qq.com/… 或 oapi.dingtalk.com/… 或 open.feishu.cn/…" style="flex:1"></div>
    <div class="row"><input id="ngBind" placeholder="绑定事件类型,逗号分隔 如 ResolutionRecorded,PayrollRun" style="flex:1"><label><input type="checkbox" id="ngOn" checked>启用</label><button onclick="saveGroup()">保存群设置</button></div>
    <div class="row"><input type="file" id="ngFile"><span class="hint">依据附件（配置留痕）</span></div><p id="ngMsg" class="msg"></p></div>`;
    h += `<h3>推送留痕（最近100）</h3>` + table([['log_id', '留痕'], ['group_id', '群'], ['event_type', '事件'], ['level', '分级'], ['digest', '摘要模式'], ['status', '状态'], ['sent_at', '时间']], logs, { event_type: v => EVENT_CN[v] || v, digest: v => v ? '是' : '否' });
    $('tabBody').innerHTML = h;
  },
  async report() {
    const rs = await api('/api/complaints');
    const CAT = { Embezzlement: '挪用侵占', Fraud: '舞弊造假', RelatedPartyTransfer: '关联利益输送', ConflictOfInterest: '利益冲突', AbuseOfPower: '滥用职权', Other: '其他' };
    const OUT = { Substantiated: '属实', PartiallySubstantiated: '部分属实', Unsubstantiated: '不属实' };
    const ST = { Open: '待调查', Investigating: '调查中', Closed: '已办结' };
    let h = `<h2>举报处理</h2><p class="muted">本系统不开放员工/部门主管登录（公司机密），举报走<b>监管邮箱</b>（地址见群通知页各群介绍，多个高层共同监督登录）。被举报≠违规：操作员作为铁面判官登记转来材料（ReportFiled）→监事/操作员调查取证（ReportInvestigated）→决议认定问责（ReportClosed·ReportHandling 决议）→属实自动整改待办；<b>情节严重（Serious）通告公司群/董事会群/监事群</b>。</p>
    <h3>举报处理列表</h3>` + table([['report_id', '编号'], ['category', '类别'], ['target', '对象'], ['source', '来源'], ['severity', '情节'], ['status', '状态'], ['outcome', '结论'], ['investigated_by', '调查人'], ['reporter', '登记渠道']], rs, { category: v => CAT[v] || v, status: v => ST[v] || v, outcome: v => OUT[v] || v || '', severity: v => v === 'Serious' ? '严重' : '一般', source: v => v === 'Mailbox' ? '监管邮箱' : v });
    h += `<div class="card"><h4>登记举报材料（操作员）</h4>
    <div class="row"><input id="rpId" placeholder="编号 RP-1(可空自动)"><select id="rpCat">${Object.entries(CAT).map(([k, v]) => `<option value="${k}">${v}</option>`).join('')}</select><select id="rpSrc"><option value="Mailbox">监管邮箱转来</option><option value="Other">其他渠道</option></select></div>
    <div class="row"><input id="rpTarget" placeholder="被举报对象"><input id="rpDesc" placeholder="情况描述（线索/材料摘要）" style="flex:1"></div>
    <div class="row"><input type="file" id="rpFile"><button onclick="fileReport()">登记入链</button></div><p id="rpMsg" class="msg"></p></div>
    <div class="card"><h4>调查取证（监事/操作员）</h4>
    <div class="row"><input id="riId" placeholder="举报编号"><input id="riFind" placeholder="调查结论与取证情况" style="flex:1"></div>
    <div class="row"><input type="file" id="riFile"><button onclick="investReport()">提交调查</button></div><p id="riMsg" class="msg"></p></div>
    <div class="card"><h4>认定办结（操作员·ReportHandling 决议）</h4>
    <div class="row"><input id="rcId" placeholder="举报编号"><input id="rcRes" placeholder="决议编号"><select id="rcOut"><option value="Substantiated">属实</option><option value="PartiallySubstantiated">部分属实</option><option value="Unsubstantiated">不属实</option></select><select id="rcSev"><option value="General">一般</option><option value="Serious">严重(群通告)</option></select></div>
    <div class="row"><input id="rcAct" placeholder="问责/整改/移送等处置" style="flex:1"><input type="file" id="rcFile"><button onclick="closeReport()">办结</button></div><p id="rcMsg" class="msg"></p></div>`;
    $('tabBody').innerHTML = h;
  },
  async ip() {
    const [ips, ias] = await Promise.all([api('/api/ip-rights'), api('/api/intangibles')]);
    const IC = { Patent: '专利权', Trademark: '商标权', Copyright: '著作权', TechSecret: '技术产权', DataRight: '数据相关权益', Franchise: '经营权利', Other: '其他产权' };
    let h = `<h2>知识产权双账簿</h2><p class="muted">产权档案记录实际拥有/控制/申请中的产权与商业价值；无形资产会计账簿只记符合 CAS6 确认条件（可辨认性+经济利益流入+成本可靠计量）的资产。<b>产权价值≠会计账面价值</b>：自研软件市场值数百万不等于可直接入账。摊销直线法按月自动、减值/处置自动结转、90 天内到期/续费自动提醒。</p>
    <h3>产权档案（含关联账面）</h3>` + table([['ip_id', '编号'], ['name', '名称'], ['category', '类别'], ['reg_no', '产权号'], ['owner_party', '权利人'], ['controller', '实际控制'], ['acquire_mode', '取得方式'], ['cost', '原始成本'], ['appraised_value', '评估价值'], ['valid_until', '有效期'], ['renew_date', '续费日'], ['status', '状态'], ['linked_asset_id', '关联资产'], ['book_value', '会计账面']], ips, { category: v => IC[v] || v });
    h += `<h3>无形资产会计账簿</h3>` + table([['asset_id', '资产'], ['ip_id', '关联产权'], ['name', '名称'], ['cost', '成本'], ['life_months', '寿命月'], ['accumulated_amort', '累计摊销'], ['impairment', '减值准备'], ['book_value', '账面价值'], ['status', '状态']], ias, {});
    h += `<div class="card"><h4>建立产权档案（操作员）</h4>
    <div class="row"><input id="ipId" placeholder="IP-1(可空)"><input id="ipName" placeholder="产权名称"><select id="ipCat">${Object.entries(IC).map(([k, v]) => `<option value="${k}">${v}</option>`).join('')}</select><input id="ipNo" placeholder="专利号/商标号/登记号"></div>
    <div class="row"><input id="ipOwner" placeholder="权利人编号（如 p-company）"><input id="ipCtrl" placeholder="实际控制主体"><input id="ipMode" placeholder="取得方式(自研/受让/许可)"><input id="ipAd" placeholder="取得日期 YYYY-MM-DD"></div>
    <div class="row"><input id="ipCost" placeholder="原始成本"><input id="ipFees" placeholder="相关费用"><input id="ipVu" placeholder="有效期 YYYY-MM-DD"><input id="ipRd" placeholder="续费日 YYYY-MM-DD"></div>
    <div class="row"><input type="file" id="ipFile"><span class="hint">证书/合同/登记文件</span><button onclick="regIp()">建档</button></div><p id="ipMsg" class="msg"></p></div>
    <div class="card"><h4>流转/争议/续费记录</h4>
    <div class="row"><input id="irId" placeholder="产权编号"><select id="irKind" onchange="irFields()"><option value="Transfer">转让</option><option value="License">授权许可</option><option value="Pledge">质押</option><option value="Dispute">争议</option><option value="Litigation">诉讼</option><option value="Renewal">续费</option><option value="StatusChange">状态变更</option><option value="Other">其他</option></select></div>
    <div id="irFields"></div>
    <div class="row"><input type="file" id="irFile"><button onclick="ipRecord()">追加记录</button><button class="ghost" onclick="ipValueForm()">评估登记</button></div><p id="irMsg" class="msg"></p></div>
    <div class="card"><h4>会计确认/摊销/减值/处置</h4>
    <div class="row"><input id="icIp" placeholder="产权编号"><input id="icCost" placeholder="入账成本"><input id="icLife" placeholder="寿命月"><select id="icPay"><option value="Bank">银行付</option><option value="AP">应付</option></select></div>
    <div class="row"><label><input type="checkbox" id="icC1">可辨认性</label><label><input type="checkbox" id="icC2">经济利益流入</label><label><input type="checkbox" id="icC3">成本可靠计量</label><input type="file" id="icFile"><button onclick="ipCap()">确认入账</button></div>
    <div class="row"><input id="iaPeriod" placeholder="摊销期间 YYYY-MM"><button onclick="ipAmort()">月度摊销(自动计算)</button><input id="iiId" placeholder="减值资产ID"><input id="iiAmt" placeholder="减值额"><button onclick="ipImpair()">减值</button></div>
    <div class="row"><input id="idId" placeholder="处置资产ID"><input id="idProc" placeholder="处置收入"><button onclick="ipDispose()">处置</button><input type="file" id="iaFile"><span class="hint">摊销/减值/处置依据</span></div><p id="iaMsg" class="msg"></p></div>
    <div id="ipDetailBox"></div>`;
    $('tabBody').innerHTML = h;
    irFields();
  },
  async esop() {
    const [ps, vds] = await Promise.all([api('/api/esop-plans'), api('/api/esop-dividends')]);
    const FC = { DirectTransfer: '直接受让老股', CapitalIncrease: '增资认购', Platform: '持股平台间接', Option: '期权', Virtual: '虚拟分红权' };
    const ST = { Applied: '已申请', Reviewed: '审核通过', Rejected: '已驳回', Granted: '已授予', Exercised: '行权完毕', Exited: '已退出' };
    let h = `<h2>员工持股与股权激励中心</h2><p class="muted">五形式分离管理，不混称实际股权：直接受让/增资认购/持股平台间接/期权（归属后行权才成股东）/虚拟分红权（仅经济权益·非股东）。自愿申请≠不经公司程序取得股权；公司授予≠自动完成法律变更（以股东名册/工商登记为准）。增资原股东优先认缴权由决议载明。<b>股权权利、岗位权限、系统操作权限分别管理</b>；股东知情查阅凭股东角色账号依法保障。上市公司员工持股须另遵专门规则，本流程适用有限责任公司。</p>
    <h3>持股计划</h3>` + table([['plan_id', '计划'], ['employee_id', '员工'], ['form', '形式'], ['status', '状态'], ['quantity', '数量'], ['ratio', '比例'], ['price', '价格'], ['granted_qty', '已授予'], ['vested_qty', '已归属'], ['exercised_qty', '已行权'], ['sbc_expense', '股份支付费用']], ps, { form: v => FC[v] || v, status: v => ST[v] || v });
    h += `<h3>虚拟分红宣告/支付</h3>` + table([['id', '编号'], ['plan_id', '计划'], ['period', '期间'], ['amount', '金额'], ['status', '状态']], vds, {});
    h += `<div class="card"><h4>入股申请/激励方案（操作员代录）</h4>
    <div class="row"><input id="esId" placeholder="ESOP-1(可空)"><input id="esEm" placeholder="员工ID"><select id="esForm">${Object.entries(FC).map(([k, v]) => `<option value="${k}">${v}</option>`).join('')}</select><select id="esOrigin"><option value="Voluntary">员工自愿</option><option value="CompanyGrant">公司激励</option></select></div>
    <div class="row"><input id="esQty" placeholder="数量(注册资本额/股数)"><input id="esRatio" placeholder="比例(0,1)虚拟/平台用"><input id="esPrice" placeholder="价格/行权价"><input id="esPP" placeholder="持股平台 partyId"></div>
    <div class="row"><input id="esVy" type="number" placeholder="归属服务年限(如3)" style="flex:1"><input id="esKpi" placeholder="业绩/其他归属条件(可空)" style="flex:2"></div>
    <div class="row"><input type="file" id="esFile"><button onclick="esopApply()">提交申请</button></div><p id="esMsg" class="msg"></p></div>
    <div class="card"><h4>资格审核 / 决议授予</h4>
    <div class="row"><input id="erId" placeholder="计划编号"><select id="erRes"><option value="Approved">通过</option><option value="Rejected">驳回</option></select><input id="erTxt" placeholder="审核意见(章程/决议/法律程序)" style="flex:1"><input type="file" id="erFile"><button onclick="esopReview()">审核</button></div>
    <div class="row"><input id="egId" placeholder="计划编号"><input id="egRes" placeholder="EsopPlan 决议号"><input id="egConfirm" placeholder="员工确认凭据引用"><input id="egFrom" placeholder="出让股东(直接受让)"><input id="egContract" placeholder="合同ID(直接受让)"><input id="egPrice" placeholder="受让对价"></div>
    <div class="row"><input type="file" id="egFile"><button onclick="esopGrant()">授予</button></div><p id="egMsg" class="msg"></p></div>
    <div class="card"><h4>归属 / 行权 / 退出</h4>
    <div class="row"><input id="evId" placeholder="计划编号"><input id="evQty" placeholder="归属数量"><input id="evFv" placeholder="授予日公允价值/股"><label><input type="checkbox" id="evMet">条件满足</label><input type="file" id="evFile"><button onclick="esopVest()">归属</button></div>
    <div class="row"><input id="exId" placeholder="计划编号"><input id="exRes" placeholder="EsopExercise 决议号"><input id="exQty" placeholder="行权数量"><input type="file" id="exFile"><button onclick="esopExercise()">行权</button></div>
    <div class="row"><input id="eeId" placeholder="计划编号"><input id="eeRes" placeholder="EsopExit 决议号"><input id="eeCap" placeholder="实股退出注册资本额"><input type="file" id="eeFile"><button onclick="esopExit()">离职/退出</button></div><p id="exMsg" class="msg"></p></div>
    <div class="card"><h4>虚拟分红（奖金性质费用化）</h4>
    <div class="row"><input id="vdId" placeholder="VD-1(可空)"><input id="vdPlan" placeholder="计划编号"><input id="vdRes" placeholder="VirtualDividend 决议号"><input id="vdAmt" placeholder="金额"><input type="file" id="vdFile"><button onclick="vdDeclare()">宣告</button></div>
    <div class="row"><input id="vpId" placeholder="宣告编号"><input id="vpAmt" placeholder="支付额"><input type="file" id="vpFile"><button onclick="vpPaid()">支付</button></div><p id="vdMsg" class="msg"></p></div>
    <div class="card"><h4>权益查询（知情查阅）</h4><div class="row"><input id="epEm" placeholder="员工ID"><button onclick="esopPos()">查询</button></div><div id="epBox"></div></div>`;
    $('tabBody').innerHTML = h;
  },
  async scan() {
    const [dv, pk, rv, lg, qc, lo, pc] = await Promise.all([api('/api/devices'), api('/api/scan-packets'), api('/api/scan-reviews'), api('/api/scan-logs'), api('/api/quality'), api('/api/logistics'), api('/api/piece-records')]);
    const AD = { usb: 'USB', serial: '串口', network: '网络', sdk: '厂商SDK', camera: '摄像头' };
    const KS = { ProductionPack: '生产贴码', WarehouseIn: '入库', WarehouseOut: '出库', WarehouseCount: '盘点', QualityCheck: '质检', Logistics: '物流', Sales: '销售' };
    let h = `<h2>扫码自动采集网关</h2><p class="muted">统一设备适配协议：USB/串口/网络/厂商SDK/摄像头桥接器在企业现场运行（scripts/scan-bridge），HMAC 签名上传；系统不绑定品牌。条码只含唯一业务标识+校验码，扫码后系统查全量记录、验真、查重；<b>自动采集不等于自动相信</b>：异常隔离+人工复核+全程留痕。质检合格自动打包贴码；生产扫码进计件工资；仓库/物流/销售扫码自动入账。</p>
    <h3>采集设备</h3>` + table([['device_id', '设备'], ['name', '名称'], ['adapter', '适配器'], ['department', '部门'], ['enabled', '启用']], dv, { adapter: v => AD[v] || v, enabled: v => v ? '是' : '否' });
    h += `<div class="card"><h4>注册设备（操作员）</h4><div class="row"><input id="dvId" placeholder="设备ID DEV-01"><input id="dvName" placeholder="名称"><select id="dvAd">${Object.entries(AD).map(([k, v]) => `<option value="${k}">${v}</option>`).join('')}</select><input id="dvDept" placeholder="部门"><input type="file" id="dvFile"><button onclick="regDevice()">注册</button></div>
    <div class="row"><input id="dvSecId" placeholder="设备ID"><button onclick="getSecret()">领取密钥(配置桥接器)</button><button onclick="rotateSecret()">轮换密钥(旧钥作废)</button><span id="dvSec" class="hint"></span></div><p id="dvMsg" class="msg"></p></div>
    <h3>业务包与条码（贴码打印）</h3>` + table([['packet_id', '包'], ['kind', '类型'], ['ref_id', '业务号'], ['barcode', '条码字符串'], ['status', '状态']], pk, { kind: v => KS[v] || v });
    h += `<div class="card"><h4>生成业务包/贴码（操作员）</h4><div class="row"><input id="pkId" placeholder="PK-1(可空)"><select id="pkKind" onchange="pkFields()">${Object.entries(KS).map(([k, v]) => `<option value="${k}">${v}</option>`).join('')}</select><input id="pkRef" placeholder="业务号(工单/物料/运单/订单)"></div>
    <div id="pkFields"></div>
    <div class="row"><input type="file" id="pkFile"><button onclick="makePacket()">生成贴码</button><button class="ghost" onclick="printLabel()">打印标签(条码字符串+明细)</button></div><p id="pkMsg" class="msg"></p></div>
    <div class="card"><h4>试扫/桥接器自测（HMAC 签名）</h4><div class="row"><input id="scDev" placeholder="设备ID"><input id="scSec" placeholder="设备密钥"><input id="scCode" placeholder="条码字符串 EQL1|…" style="flex:1"><button onclick="testScan()">扫描上传</button></div><p id="scMsg" class="msg"></p></div>
    <h3>异常复核（操作员）</h3>` + table([['review_id', '复核'], ['packet_id', '包'], ['kind', '类型'], ['reason', '原因'], ['status', '状态'], ['result', '结果']], rv, { kind: v => KS[v] || v });
    h += `<div class="row"><input id="rvId" placeholder="复核单号"><select id="rvRes"><option value="Approved">通过放行</option><option value="Rejected">驳回作废</option></select><button onclick="resolveReview()">处理</button></div><p id="rvMsg" class="msg"></p>
    <h3>质检记录</h3>` + table([['qc_id', '质检'], ['batch', '批次'], ['product', '产品'], ['inspector', '检验人'], ['standard', '标准'], ['result', '结果'], ['qty', '数量']], qc, { result: v => v === 'Pass' ? '合格' : '不合格' });
    h += `<h3>物流扫码</h3>` + table([['id', '记录'], ['tracking', '运单'], ['stage', '阶段'], ['batch', '批次'], ['status', '状态']], lo, {});
    h += `<h3>计件台账（进薪酬自动算）</h3>` + table([['id', '记录'], ['employee_id', '员工'], ['process', '工序'], ['qty', '合格数'], ['period', '期间'], ['order_no', '工单']], pc, {});
    h += `<h3>扫描留痕（最近200）</h3>` + table([['log_id', '留痕'], ['device_id', '设备'], ['result', '结果'], ['detail', '说明'], ['at', '时间']], lg, {});
    $('tabBody').innerHTML = h;
    pkFields();
  },
  async contract() {
    const d = await api('/api/contracts');
    let h = '<h2>合同中心（凡关系必有合同 · 合同版本=规则版本）</h2>';
    if (d.missingLaborContract?.length) h += `<div class="msg err">红牌：${d.missingLaborContract.map(e => esc(e.name)).join('、')} 缺失有效劳动合同，已生成补签待办</div>`;
    h += table([['contract_id', '编号'], ['contract_type', '类型'], ['category', '类别'], ['secrecy', '密级'], ['status', '状态'], ['expires_on', '到期'], ['daysLeft', '剩余天数'], ['parties', '当事人']], d.contracts,
      { secrecy: v => tag(v, { Public: 'dim', Internal: 'dim', Restricted: 'warn', Private: 'err' }), status: v => tag({ Signed: '生效', Superseded: '已替代', Terminated: '已解除', Renewed: '已续签', Archived: '已归档' }[v] || v, { 生效: 'ok', 已替代: 'dim', 已解除: 'warn', 已续签: 'dim', 已归档: 'dim' }), daysLeft: v => v == null ? '—' : (v < 0 ? tag('已过期', 'err') : (v <= 30 ? tag(v + ' 天', 'warn') : v + ' 天')), contract_id: (v, r) => r.secrecy === 'Private' ? `${esc(v)} <button class="ghost" onclick="accessPrivate('${esc(v)}')">授权查阅(留痕)</button>` : esc(v) });
    const ml = (d.contracts || []).flatMap(c => (c.milestones || []).map(m => ({ contract: c.contract_id, milestone: m.milestone, performedOn: m.performedOn, amount: m.amount })));
    h += `<h3>履约里程碑（${ml.length} 条）</h3>` + table([['contract', '合同'], ['milestone', '里程碑'], ['performedOn', '履约日期'], ['amount', '金额']], ml, { amount: money })
      + `<p class="hint">生命周期：签署→履约（登记里程碑）→续签（新合同填 renewalOf=旧编号，旧合同自动标已续签）/补充（supplementOf）/解除→归档（仅已解除/已续签/已替代/已过期可归档）。剩余≤30天标黄、过期标红；到期预警在签署时自动生成待办。原文本与履约记录永久保留。</p>`;
    $('tabBody').innerHTML = h;
  },
  async module() {
    const ms = await api('/api/modules');
    const PRQ = { ResolutionKind: '需决议', CompanyType: '需企业类型', IndustryTag: '需行业标签' };
    $('tabBody').innerHTML = '<h2>模块开关与先决条件（迁移需决议入链 · 关闭不删数据）</h2>' +
      `<div class="panel hint">开关规则：① 治理地基模块（财务/人事/税务/合同/社保等）<b>不可关闭</b>，这是制度不是缺陷；② 扩展模块默认关闭，开启三步：先录「模块授权 ModuleAuth」决议（M14 需 Listing、M15 需 Financing+ComplianceCheck、M20 需 ExternalInvest、M12 需 DeptSetup）→ 再录「模块开关 ModuleSwitch」决议（params 写明 moduleId 与 targetState）→ 操作员提交 ModuleSwitchChanged 事件绑定决议；③ 停用可停模块后历史数据只读保留，下游自动收到停用通知。</div>` +
      table([['module_id', '模块'], ['name', '名称'], ['state', '状态'], ['mandatory', '治理地基'], ['prereqs', '先决条件'], ['resolution_no', '决议依据']], ms,
        { state: v => tag(v, { Enabled: 'ok', Disabled: 'dim', Suspended: 'warn', Archived: 'dim' }), mandatory: v => v ? '不可关闭' : '可开关', prereqs: v => v.length ? v.map(p => esc((PRQ[p.kind] || p.kind) + '：' + (RESKIND_CN[p.value] || p.value))).join('<br>') : '—' });
  },
  async todo() {
    const ts = await api('/api/todos');
    $('tabBody').innerHTML = '<h2>待办与告警</h2><p class="hint">办结=这件事在现实中办完了（如报税完成、参保完成）。操作员点「上传依据并办结」，选择办结凭证（回执/截图/文件）上传后自动办结入链，无需手填哈希。</p>' + table([['todo_id', '编号'], ['kind', '类型'], ['title', '事项'], ['status', '状态'], ['detail', '明细']], ts,
      { kind: v => tag(cn(TODO_CN, v), { 安全告警: 'err', 流水异常: 'err', 税务申报: 'warn', 强制分红提示: 'warn' }), status: v => tag(v, { Open: 'warn', Done: 'ok' }), todo_id: (v, r) => esc(v) + (r.status === 'Open' && ME.role === 'Operator' ? ` <button class="ghost" onclick="showDoneTodo('${esc(v)}')">上传依据并办结</button>` : '') });
  },
  async account() {
    const p = await api('/api/my-profile');
    $('tabBody').innerHTML = `<h2>个人账号（资料与凭据本人自维护 · 操作员不可查看他人密码）</h2>
    <p class="hint">安全提示：30分钟无操作自动退出登录（服务端会话同步失效，刷新不会恢复登录态）。</p>
    <div class="panel"><p class="row"><b>${esc(p.displayName)}</b> · ${esc((ROLES.find(r => r[0] === p.role) || [])[1] || p.role)} ${p.partyId ? '· 股东身份 ' + esc(p.partyId) : ''} · 实名 ${esc(p.realName || '')} · 证件 ${esc(p.idMasked || '')}</p>
    <p class="hint">登录密码与操作密码仅本人设置、PBKDF2 哈希存证（不可逆）；忘记时请操作员发送一次性重置链接（24小时有效），操作员不能查看或代设。重要操作须操作密码二次认证。姓名/身份证/银行/社保修改须二次核验并留痕；联系方式可自行修改。</p></div>
    <div class="card"><h4>个人实名与账户资料（修改须操作密码二次核验）</h4>
      <div class="grid2">
        <div><label>真实姓名</label><input id="acRealName" value="${esc(p.realName || '')}"></div>
        <div><label>身份证号（18位）</label><input id="acIdNumber" placeholder="修改须核验" maxlength="18"></div>
        <div><label>银行账号</label><input id="acBank" value="${esc(p.bankAccount || '')}"></div>
        <div><label>社保账号</label><input id="acSocial" value="${esc(p.socialAccount || '')}"></div>
      </div>
      <div class="row"><input id="acIdOp" type="password" placeholder="操作密码（二次核验）"><button onclick="saveIdentity()">核验并保存</button></div><p id="acIdMsg" class="msg"></p></div>
    <div class="card"><h4>联系方式（本人自行修改）</h4>
      <div class="grid2">
        <div><label>微信号</label><input id="acWechat" value="${esc(p.wechat || '')}"></div>
        <div><label>支付宝</label><input id="acAlipay" value="${esc(p.alipay || '')}"></div>
        <div><label>钉钉号</label><input id="acDingtalk" value="${esc(p.dingtalk || '')}"></div>
        <div><label>邮箱</label><input id="acEmail" value="${esc(p.email || '')}"></div>
      </div>
      <button onclick="saveContact()">保存联系方式</button><p id="acCtMsg" class="msg"></p></div>
    <div class="card"><h4>修改登录密码</h4><div class="row"><input id="acOld" type="password" placeholder="原登录密码"><input id="acNew" type="password" placeholder="新登录密码(≥8位)"><button onclick="chgPwd()">修改（原会话失效）</button></div><p id="acMsg" class="msg"></p></div>
    <div class="card"><h4>${p.hasOp ? '修改操作密码' : '设置操作密码（重要操作二次认证必需）'}</h4><div class="row"><input id="acLogin" type="password" placeholder="登录密码核验">${p.hasOp ? '<input id="acOldOp" type="password" placeholder="原操作密码">' : ''}<input id="acNewOp" type="password" placeholder="新操作密码(≥8位)"><button onclick="chgOp()">设置/修改</button></div><p id="acOpMsg" class="msg"></p></div>
    <div class="card"><h4>操作员交接（与我相关）</h4><div id="acHoBox" class="hint">加载中…</div></div>
    <div class="card"><h4>个人档案（工作证式全员档案 · 本人可维护联系方式与相片）</h4><div id="acArBox" class="hint">加载中…</div></div>`;
    try {
      const hs = await api('/api/handovers');
      $('acHoBox').innerHTML = hs.length ? table([['handover_id', '交接单'], ['from_user', '原操作员'], ['to_user', '接任者'], ['status', '状态'], ['effective_at', '生效时点']], hs,
        { status: v => tag(v, { Pending: 'warn', Accepted: 'warn', Closed: 'ok', Cancelled: 'dim' }), handover_id: (v, r) => esc(v) + (r.to_user === ME.userId && r.status === 'Pending' ? ` <button class="ghost" onclick="hoAccept('${esc(v)}')">确认接任</button>` : '') + (r.to_user === ME.userId && r.status === 'Accepted' ? ` <button class="ghost" onclick="hoComplete('${esc(v)}')">完成交接</button>` : '') + (r.from_user === ME.userId && (r.status === 'Pending' || r.status === 'Accepted') ? ` <button class="ghost" onclick="hoCancel('${esc(v)}')">撤销</button>` : '') })
        : '暂无与我相关的交接单。';
    } catch (e) { $('acHoBox').textContent = e.message; }
    try { await loadMyArchive(); } catch (e) { $('acArBox').textContent = e.message; }
  },
  async events() {
    const es = await api('/api/events?limit=100');
    $('tabBody').innerHTML = '<h2>不可篡改事件流（Append-Only · 哈希链）</h2>' +
      table([['seq', '#'], ['event_type', '类型'], ['actor_id', '发起人'], ['occurred_at', '时间'], ['resolution_no', '决议'], ['hash', '哈希'], ['payload', '内容']], es,
        { event_type: v => cnSub(EVENT_CN, v), hash: v => `<code class="hint">${esc(v?.slice(0, 16))}…</code>`, payload: v => `<button class="ghost" onclick='showJson(${esc(JSON.stringify(v))})'>查看</button>` });
  },
  async submit() {
    if (ME.role !== 'Operator') { $('tabBody').innerHTML = '<div class="msg err">单一授权操作员模式：仅操作员可录入。决策在会议、计算在引擎、执行在一人、监督在全员。</div>'; return; }
    $('tabBody').innerHTML = `<h2>操作员录入（无决议不提交 · 无依据不生效 · 提交即推送工作群）</h2>
    <p class="hint">标准流程：① 上传依据附件 → ② 录入会议决议（表单中填清批准的事项与数字）→ ③ 提交业务事件并绑定决议编号（录入内容与决议自动一致性比对）。执行/采集类（实缴、收入、工资计算、流水导入等）凭依据直录。所有输入项均为中文表单，无需任何代码。</p>
    <div class="grid2"><div>
      <h3>1. 事件类型</h3><select id="evType" onchange="evTemplate()">${Object.keys(TEMPLATES).map(t => `<option value="${t}">${EVENT_CN[t] || t}</option>`).join('')}</select>
      <h3>2. 决议编号（执行/采集类可留空）</h3><div class="row"><input id="evRes" list="resList" placeholder="如 RES-2026-001（可下拉选择）" onchange="evFillFromRes()" style="flex:1"><datalist id="resList"></datalist><button class="ghost" onclick="evFillFromRes()">从决议带入参数</button></div>
      <p class="hint">下拉只列“已通过且未执行”的决议；选中后自动把决议批准的数字带入下方表单，防止录入与决议不一致被退回。</p>
      <h3>3. 依据附件（上传自动入链存证）</h3><input type="file" id="evFile"><button class="blue" onclick="uploadEvidence()">上传依据</button><div id="evList" class="hint"></div>
      <h3>4. 业务参数（按中文提示填写，数字由引擎计算并与决议自动比对）</h3><div id="evFields"></div>
      <div class="row" id="evOpRow" style="display:none"><b style="min-width:110px">操作密码</b><input id="evOp" type="password" placeholder="重要操作二次认证（本人操作密码）" style="flex:1"></div>
      <button onclick="submitEvent()">提交生效（入链 + 自动联动 + 推送）</button>
      <button class="warn" onclick="refuse()">一键拒绝违规指令并留痕（直达监事/全体股东）</button>
    </div><div><h3>提交结果 / 影响清单</h3><div id="evResult" class="msg"></div><div id="evImpacts"></div></div></div>`;
    evTemplate();
    try {
      const rs = await api('/api/resolutions'); window.RES_CACHE = rs;
      $('resList').innerHTML = rs.filter(r => r.passed && !r.consumed).map(r => `<option value="${esc(r.resolution_no)}">${esc(r.title)}（${RESKIND_CN[r.kind] || r.kind}）</option>`).join('');
    } catch { }
  },
  async group() {
    const isOp = ME.role === 'Operator';
    let grants = [], kids = [];
    if (isOp) { try { grants = await api('/api/group/grants'); kids = await api('/api/group/children'); } catch { } }
    let ov = { children: [] };
    try { ov = await api('/api/group/overview'); } catch { }
    let cons = null, internals = [];
    try { cons = await api('/api/group/consolidated'); } catch { }
    if (isOp) { try { internals = await api('/api/group/internal-parties'); } catch { } }
    let h = `<h2>集团总览（只读向下 · 无操作权） <button class="ghost" onclick="printReport('集团总览')">导出本页 PDF</button></h2>
    <p class="hint">各公司均为独立 EquiLedger 实例（可分布全国/海外）。上级在此登记下级签发的“只读浏览凭证”，仅能<b>查看</b>下级汇总情况；集团通道不开放任何写接口，下级也没有查看上级的通道。下级操作员吊销凭证后，上级立即无法读取。</p>`;
    h += (ov.children || []).length ? ov.children.map(k => groupCard(k, 0)).join('') : '<p class="hint">尚未登记下级公司。</p>';
    if (cons) {
      const s = cons.sums, cd = cons.consolidated, ca = cons.candidates;
      h += `<div class="panel"><h3>集团合并报表工作底稿（${cons.nodeCount} 层公司只读加总 · 抵消由操作员确认） <button class="ghost" onclick="printReport('集团合并工作底稿')">导出本页 PDF</button></h3>
      <p class="hint">合并数＝各层快照简单加总 − 已登记抵消分录。内部应收/应付候选按各层「内部往来名录」自动提取（名称须与对方账面客户/供应商一致），可一键登记；其余抵消（内部收入/成本、未实现利润、内部投资/权益）由操作员凭凭据登记，系统不自动猜测。</p>
      ${table([['name', '公司'], ['assets', '总资产'], ['liabilities', '总负债'], ['equity', '净资产'], ['netProfit', '本月净利'], ['internalReceivable', '内部应收候选'], ['internalPayable', '内部应付候选']], cons.nodes, { assets: money, liabilities: money, equity: money, netProfit: money, internalReceivable: money, internalPayable: money })}
      <div class="row"><span>加总：总资产 ${money(s.assets)}</span><span>总负债 ${money(s.liabilities)}</span><span>净资产 ${money(s.equity)}</span><span>净利 ${money(s.netProfit)}</span></div>
      <div class="row"><span>内部应收候选合计 ${money(ca.internalReceivable)}</span>${isOp && ca.internalReceivable > 0 ? `<button class="ghost" onclick="consAuto('InternalReceivable',${ca.internalReceivable})">一键登记抵消</button>` : ''}<span>内部应付候选合计 ${money(ca.internalPayable)}</span>${isOp && ca.internalPayable > 0 ? `<button class="ghost" onclick="consAuto('InternalPayable',${ca.internalPayable})">一键登记抵消</button>` : ''}</div>
      <div class="row"><span><b>合并后：总资产 ${money(cd.assets)}</b></span><span><b>总负债 ${money(cd.liabilities)}</b></span><span><b>净资产 ${money(cd.equity)}</b></span><span><b>净利 ${money(cd.netProfit)}</b></span></div>
      ${table([['kind', '抵消种类'], ['amount', '金额'], ['note', '依据备注'], ['created_at', '登记时间'], ['id', '操作']], cons.entries, { kind: v => (cons.kinds.find(k => k.kind === v) || {}).cn || v, amount: money, id: v => isOp ? `<button class="ghost" onclick="consDel(${v})">删除</button>` : '' })}
      ${isOp ? `<div class="row"><select id="ceKind">${cons.kinds.map(k => `<option value="${k.kind}">${k.cn}（${k.effect}）</option>`).join('')}</select><input id="ceAmount" type="number" step="0.01" placeholder="抵消金额" style="width:160px"><input id="ceNote" placeholder="内部交易凭据备注（合同号/流水号）" style="flex:1"><button onclick="consAdd()">登记抵消分录</button></div>` : ''}
      </div>`;
    }
    if (isOp) {
      h += `<div class="panel"><h3>登记下级公司（EquiLedger 实例或第三方软件，登记时自动校验）</h3>
      <div class="row"><input id="gcName" placeholder="下级公司名"><select id="gcKind"><option value="equi">EquiLedger 实例</option><option value="third">第三方软件（金蝶/用友等）</option></select><input id="gcUrl" placeholder="https://sub.example.com（第三方填完整接口地址）" style="flex:1"><input id="gcTok" placeholder="只读浏览凭证（EquiLedger 填）" style="flex:1"><button onclick="groupAddChild()">登记并校验</button></div>
      <div class="grid2">
        <div><label>第三方请求方式</label><select id="gcMethod"><option>GET</option><option>POST</option></select></div>
        <div><label>第三方请求头（JSON，如鉴权）</label><input id="gcHeaders" placeholder='{"Authorization":"Bearer …"}' style="width:100%"></div>
      </div>
      <div class="row"><input id="gcBody" placeholder="POST 请求体（JSON 字符串，GET 留空）" style="flex:1"></div>
      <div class="row"><input id="gcMap" placeholder='字段映射 JSON（留空=对方已按标准快照形状提供），如 {"totalAssets":"Result.Rows.0.FAmount"}' style="flex:1"></div>
      <p class="hint">第三方对接只读：本系统只调用对方查询接口，绝不写入对方软件。对方需开放 API 并提供只读账号/密钥；映射把对方返回的字段路径对应到 总资产/净资产/净利/员工数 等标准字段。</p>
      ${table([['name', '公司'], ['kind', '类型'], ['base_url', '地址'], ['last_ok', '最近成功读取'], ['id', '操作']], kids, { kind: v => v === 'third' ? '第三方软件' : 'EquiLedger', id: v => `<button class="ghost" onclick="groupRemoveChild(${v})">移除</button>` })}
      <h3>集团内部往来对象名录（本公司账面客户/供应商中的集团内公司）</h3>
      <div class="row"><input id="ipName" placeholder="内部公司名（须与账面客户/供应商名称一致）"><input id="ipNote" placeholder="备注（如：控股B／孙公司C）" style="flex:1"><button onclick="groupAddInternal()">加入名录</button></div>
      ${table([['name', '内部公司'], ['note', '备注'], ['added_at', '加入时间'], ['id', '操作']], internals, { id: v => `<button class="ghost" onclick="groupDelInternal(${v})">移除</button>` })}
      <h3>向上级签发只读浏览凭证（本公司作为下级）</h3>
      <div class="row"><input id="ggParent" placeholder="上级公司名"><input id="ggDays" type="number" placeholder="有效天数(0=长期)" style="width:160px"><button onclick="groupGrant()">签发凭证</button></div>
      <div id="ggMsg" class="msg"></div>
      ${table([['parent_name', '上级公司'], ['enabled', '状态'], ['created_at', '签发时间'], ['expires_at', '到期'], ['last_used', '最近使用'], ['id', '操作']], grants, { enabled: v => v ? '<span class="tag ok">有效</span>' : '<span class="tag dim">已吊销</span>', id: (v, r) => r.enabled ? `<button class="ghost" onclick="groupRevoke(${v})">吊销</button>` : '' })}
      </div>`;
    }
    $('tabBody').innerHTML = h;
  },
  async legal() {
    $('tabBody').innerHTML = `<h2>法务库（常见事项应对方案 · 关键词搜索 · 条款可直接写入合同）</h2>
    <div class="row"><input id="legalQ" placeholder="关键词：社保 / 竞业 / 担保 / 分红 / 个体户 / 辞退…" style="max-width:420px"><button onclick="searchLegal()">搜索</button><button class="ghost" onclick="searchLegal(true)">全部</button></div>
    ${ME.role === 'Operator' ? '<p class="hint">操作员可凭依据新增条目：在「操作员录入」选「法务库新增条目（LegalEntryAdded）」提交，入链后全员可检索。</p>' : ''}
    <div id="legalList"></div>`;
    $('legalQ').addEventListener('keydown', e => { if (e.key === 'Enter') searchLegal(); });
    await searchLegal(true);
  },
  async audit() {
    const lic = await api('/api/license-status');
    const licCn = { valid: '授权有效', grace: '离线宽限', unconfigured: '未配置授权', expired: '已过期', invalid: '无效', tampered: '篡改暂停', suspended: '平台暂停', offline_expired: '离线超宽限' }[lic.status] || lic.status;
    $('tabBody').innerHTML = `<h2>审计与验真</h2>
    <div class="panel m-card"><span>商业授权 ${tag(licCn, { 授权有效: 'ok', 离线宽限: 'warn', 未配置授权: 'dim' })} ${lic.enforce ? '<span class="tag warn">强制开</span>' : '<span class="tag dim">强制关</span>'}</span><span class="hint">${esc(lic.message)}${lic.expiresAt ? ' · 到期 ' + esc(String(lic.expiresAt).slice(0, 10)) : ''}</span></div>
    <button onclick="doVerify()">一键验真（哈希链 + 签名 + 全量复算比对）</button>
    <button class="blue" onclick="exportPkg()">导出证据包（司法友好格式）</button>
    ${ME.role === 'Operator' || ME.role === 'Supervisor' ? '<button class="ghost" onclick="doAnchor()">链头锚定</button>' : ''}
    <div id="verifyResult"></div>`;
  },
  async archives() {
    const rows = await api('/api/archives');
    $('tabBody').innerHTML = `<h2>档案管理（全员表单 · 治理身份与操作员可见全部 · 点击展开详细档案）</h2>
    <p class="hint">档案含：个人相片（工作证式，禁止AI/美颜处理照）、身份证前后照与脱敏号码、联系方式、雇佣信息、社保/工资银行账号、特长、部门职位、入离职时间；离职档案保留2年。占股/分红/绩效/工资明细为只读联动（敏感变更走线上决议）。董事长/股东/监事可修改本人档案；操作员可维护全员，雇佣敏感字段须线上通过决议。</p>
    <div class="row"><button class="blue" onclick="window.open('/archive-form.html','_blank')">下载空白档案表（A4打印·填写贴相片后高清拍照交操作员）</button>
    ${ME.role === 'Operator' ? '<button onclick="showArCreate()">上传档案表照片·录入建档</button>' : ''}</div>
    <div id="arCreateBox"></div>
    ${table([['archive_id', '档案号'], ['name', '姓名'], ['emp_no', '编号'], ['subject_type', '类别'], ['department', '部门'], ['position', '职位'], ['hire_date', '入职'], ['leave_date', '离职'], ['status', '状态'], ['op', '操作']], rows,
      { subject_type: v => v === 'Account' ? '账号持有人' : '员工', status: v => tag(v, { Active: 'ok', Archived: 'dim' }), op: (v, r) => `<button class="ghost" onclick="openArchive('${esc(r.archive_id)}')">查看</button>` })}`;
  },
  async seals() { $('tabBody').innerHTML = await renderSeals(); }
};

async function searchLegal(all) {
  const q = all ? '' : $('legalQ').value.trim();
  const rows = await api('/api/legal' + (q ? '?q=' + encodeURIComponent(q) : ''));
  $('legalList').innerHTML = rows.length ? rows.map(r => `<div class="panel">
    <b>${esc(r.title)}</b> <span class="tag ${r.origin === 'System' ? 'dim' : 'ok'}">${r.origin === 'System' ? '系统预置' : '事件新增'}</span>
    <div class="hint">关键词：${esc(r.keywords)}</div>
    <p>${esc(r.scenario)}</p>
    ${(r.options || []).map(o => `<div class="deriv"><b>${esc(o.label)}</b><div class="f">${esc(o.action)}</div><div class="p">依据：${esc(o.basis)}</div></div>`).join('')}
    ${r.clause_template ? `<div class="row"><pre style="flex:1">${esc(r.clause_template)}</pre><button class="ghost" onclick='copyClause(${esc(JSON.stringify(r.clause_template))})'>复制条款（粘贴进合同）</button></div>` : ''}
  </div>`).join('') : '<p class="hint">无匹配条目，换个关键词试试。</p>';
}
function copyClause(text) {
  navigator.clipboard?.writeText(text).then(() => alert('条款已复制。在「操作员录入 → 合同签署」的 clauses 数组或合同文档中粘贴使用。'))
    .catch(() => showJson(text));
}
function derivHtml(c) {
  let h = `<div class="panel"><b>${esc(c.kind)}</b> ${esc(c.subject ?? '')} = <b>${money(c.amount)}</b> <span class="tag dim">${esc(c.status)}</span>`;
  for (const r of c.derivation || []) h += `<div class="deriv"><b>${esc(r.step)}</b><div class="f">${esc(r.formula)}</div><div class="p">规则 ${esc(r.ruleRef)} · 依据 ${esc(r.policy)}</div></div>`;
  return h + '</div>';
}
function showJson(v) { $('modalTitle').textContent = '明细'; $('modalBody').innerHTML = humanHtml(v); $('modal').style.display = 'flex'; }
function closeModal() { $('modal').style.display = 'none'; }

async function vote() {
  try {
    const v = $('voteApprove').value;
    const payload = { resolutionNo: $('voteNo').value, approve: v === 'true', abstain: v === 'abstain', role: ME.role };
    if (ME.partyId) payload.partyId = ME.partyId;
    let evidence = [];
    if (v === 'true') { const sig = await signPad({ doc: '决议 ' + $('voteNo').value, opinion: '赞成' }); if (sig) { if (sig.method === 'LocalBio') { await api('/api/sign/localbio', 'POST', Object.assign({ eventType: 'ResolutionVoted', payload, evidence: [] }, sig.bio)); $('voteMsg').className = 'msg ok'; $('voteMsg').textContent = '表决已入链（Passkey 本人断言签署）'; openTab('res'); return; } evidence = [sig]; payload.signatureHash = sig.hash; } }
    const j = await api('/api/events', 'POST', { type: 'ResolutionVoted', payload, evidence });
    $('voteMsg').className = 'msg ok'; $('voteMsg').textContent = '表决已入链：' + j.hash;
    openTab('res');
  } catch (e) { $('voteMsg').className = 'msg err'; $('voteMsg').textContent = e.message; }
}
async function commentRes() {
  try {
    const j = await api('/api/events', 'POST', { type: 'ResolutionComment', payload: { resolutionNo: $('rcNo').value, comment: $('rcText').value, role: ME.role }, evidence: [] });
    $('rcMsg').className = 'msg ok'; $('rcMsg').textContent = '质询/意见已入链：' + j.hash.slice(0, 16) + '…';
    openTab('res');
  } catch (e) { $('rcMsg').className = 'msg err'; $('rcMsg').textContent = e.message; }
}
const BODY_CN = { Shareholders: '股东会', Board: '董事会', Supervisory: '监事会' };
const ROLE_CN = { Operator: '授权操作员', Chairman: '董事长', Director: '董事', Shareholder: '股东', Supervisor: '监事', Admin: 'IT管理员', Employee: '员工', FormerOperator: '原操作员' };
const SEAL_KIND_CN = { Legal: '公司法定名称章', Contract: '合同专用章', Finance: '财务专用章', Business: '其他业务印章', Personal: '个人名章' };
const SIGN_METHOD_CN = { InternalConfirm: '普通内部确认', Handwrite: '手机手写签名', PrintMark: '数字指印标记(屏幕按压)', PrintImage: '数字指印(图像采集/上传)', PaperPrint: '真实纸面手印', LocalBio: '手机本地生物验证(Passkey)', ReliableESign: '正式电子签名(认证服务)', CompanySeal: '公司电子盖章' };
async function quickVote(no, approve) {
  try {
    const payload = { resolutionNo: no, partyId: ME.partyId, approve, role: ME.role };
    let evidence = [];
    if (approve) { const sig = await signPad({ doc: '决议 ' + no, opinion: '赞成' }); if (sig) { if (sig.method === 'LocalBio') { await api('/api/sign/localbio', 'POST', Object.assign({ eventType: 'ResolutionVoted', payload, evidence: [] }, sig.bio)); alert('表决已入链（Passkey 本人断言签署）'); openTab(curTab); return; } evidence = [sig]; payload.signatureHash = sig.hash; } }
    const j = await api('/api/events', 'POST', { type: 'ResolutionVoted', payload, evidence });
    alert('表决已入链：' + j.hash.slice(0, 16) + '…');
    openTab(curTab);
  } catch (e) { alert(e.message); }
}
// 1.9.3 一键导出当前页报表为 PDF：打开打印视图（浏览器“另存为 PDF”），按钮/输入框自动隐藏，表头带期间与生成时间
function printReport(title) {
  const body = $('tabBody').innerHTML;
  const w = window.open('', '_blank');
  if (!w) return alert('浏览器拦截了弹窗，请允许本站弹窗后重试');
  w.document.write(`<!DOCTYPE html><html lang="zh"><head><meta charset="utf-8"><title>${esc(title)}</title><style>
  body{font-family:"Microsoft YaHei",sans-serif;color:#111;margin:24px;font-size:13px}
  h2{font-size:20px;margin:0 0 4px} h3{font-size:15px;border-bottom:1px solid #999;padding-bottom:3px;margin:18px 0 8px} h4{font-size:13px;margin:10px 0 4px}
  table{border-collapse:collapse;width:100%;margin:6px 0} th,td{border:1px solid #888;padding:4px 8px;text-align:left;vertical-align:middle}
  th{background:#eee} button,input[type=file],select{display:none!important} input{border:none;font-size:13px}
  .tag{border:1px solid #888;border-radius:3px;padding:0 4px;font-size:11px} .hint{color:#555;font-size:12px}
  .grid2{display:block} .panel,.m-card,.card{border:1px solid #bbb;padding:8px;margin:6px 0;page-break-inside:avoid}
  .printhd{border-bottom:2px solid #333;padding-bottom:6px;margin-bottom:10px}
  @media print{ .no-print{display:none} }
  </style></head><body>
  <div class="printhd"><h2>${esc(title)}</h2><div class="hint">生成时间：${new Date().toLocaleString('zh-CN')} · 数据与治理事件链同源，可逐笔追溯 · 本文件为经营报表快照，正式对外报表须按适用会计准则复核</div></div>
  ${body}
  <div class="hint" style="margin-top:16px;border-top:1px solid #999;padding-top:6px">玄铁栈道 EquiLedger · 企业智能计算治理系统 · 打印/另存为 PDF 即完成导出</div>
  <script>window.onload=function(){setTimeout(function(){window.print()},300)}<\/script></body></html>`);
  w.document.close();
}
async function downloadBatch(period) {
  const r = await fetch('/api/payroll-batch?period=' + encodeURIComponent(period), { headers: { 'Authorization': 'Bearer ' + TOKEN } });
  if (!r.ok) return alert((await r.json()).error || '下载失败');
  const blob = await r.blob();
  const a = document.createElement('a'); a.href = URL.createObjectURL(blob); a.download = `payroll-batch-${period}.csv`; a.click();
}
function showPayPaid(period, net) {
  $('modalTitle').textContent = '确认发放 ' + period;
  $('modalBody').innerHTML = `<p class="hint">银行代发完成后，上传银行回单（批量代发回执）。系统核对确认金额=实发合计一致后自动入链闭环，全员收到发放通知：</p>
    <p>实发合计：<b>${money(net)}</b> 元</p>
    <input type="file" id="payPaidFile"><br><br>
    <button onclick="submitPayPaid('${esc(period)}',${net})">上传回单并确认发放</button><div id="payPaidMsg" class="msg"></div>`;
  $('modal').style.display = 'flex';
}
async function submitPayPaid(period, net) {
  const f = $('payPaidFile').files[0];
  if (!f) { $('payPaidMsg').className = 'msg err'; $('payPaidMsg').textContent = '请先选择银行回单文件'; return; }
  try {
    const fd = new FormData(); fd.append('file', f);
    const r = await fetch('/api/evidence', { method: 'POST', headers: { 'Authorization': 'Bearer ' + TOKEN }, body: fd });
    const j = await r.json(); if (!r.ok) throw new Error(j.error);
    await api('/api/events', 'POST', { type: 'PayrollPaid', payload: { period, totalAmount: net }, evidence: [{ name: j.fileName, hash: j.hash }] });
    closeModal(); openTab('pay');
  } catch (e) { $('payPaidMsg').className = 'msg err'; $('payPaidMsg').textContent = e.message; }
}
async function accessPrivate(id) {
  const purpose = prompt('查阅目的（访问行为全程入链留痕）：'); if (purpose === null) return;
  try { const j = await api(`/api/contracts/${id}/access`, 'POST', { purpose, dualAuthorized: ME.role === 'Supervisor' }); showJson(j); }
  catch (e) { alert(e.message); }
}
function showDoneTodo(id) {
  $('modalTitle').textContent = '办结待办 ' + id;
  $('modalBody').innerHTML = `<p class="hint">选择办结凭证（申报回执/参保凭证/付款回单等），上传后自动办结入链：</p>
    <input type="file" id="todoFile"><br><br>
    <button onclick="submitDoneTodo('${esc(id)}')">上传依据并办结</button><div id="todoDoneMsg" class="msg"></div>`;
  $('modal').style.display = 'flex';
}
async function submitDoneTodo(id) {
  const f = $('todoFile').files[0];
  if (!f) { $('todoDoneMsg').className = 'msg err'; $('todoDoneMsg').textContent = '请先选择文件'; return; }
  try {
    const fd = new FormData(); fd.append('file', f);
    const r = await fetch('/api/evidence', { method: 'POST', headers: { 'Authorization': 'Bearer ' + TOKEN }, body: fd });
    const j = await r.json(); if (!r.ok) throw new Error(j.error);
    await api('/api/events', 'POST', { type: 'TodoCompleted', payload: { todoId: id }, evidence: [{ name: j.fileName, hash: j.hash }] });
    closeModal(); openTab('todo');
  } catch (e) { $('todoDoneMsg').className = 'msg err'; $('todoDoneMsg').textContent = e.message; }
}
let evEvidence = [];
async function uploadEvidence() {
  const f = $('evFile').files[0]; if (!f) return alert('选择文件');
  const fd = new FormData(); fd.append('file', f);
  const r = await fetch('/api/evidence', { method: 'POST', headers: { 'Authorization': 'Bearer ' + TOKEN }, body: fd });
  const j = await r.json();
  if (!r.ok) return alert(j.error);
  evEvidence.push({ name: j.fileName, hash: j.hash });
  $('evList').innerHTML = evEvidence.map(e => `✓ ${esc(e.name)} <code>${e.hash.slice(0, 16)}…</code>`).join('<br>');
}
async function evPost(type, payload, resNo, fileId, msgId) {
  const f = $(fileId)?.files?.[0];
  if (!f) { $(msgId).className = 'msg err'; $(msgId).textContent = '请先选择依据附件（凡变更必有依据）'; return null; }
  const op = CRIT.has(type) ? await askOp() : null;
  if (CRIT.has(type) && !op) { $(msgId).className = 'msg err'; $(msgId).textContent = '已取消：重要操作需本人操作密码二次认证'; return null; }
  const fd = new FormData(); fd.append('file', f);
  const r = await fetch('/api/evidence', { method: 'POST', headers: { 'Authorization': 'Bearer ' + TOKEN }, body: fd });
  const j = await r.json(); if (!r.ok) throw new Error(j.error);
  return api('/api/events', 'POST', { type, resolutionNo: resNo || null, payload, evidence: [{ name: j.fileName, hash: j.hash }], opSecret: op || undefined });
}
// 重要操作清单（与服务端 Guard.CriticalOps 同口径）：操作密码二次认证
const CRIT = new Set(['ShareSubscription', 'ShareTransfer', 'ShareExit', 'ShareholderDeceased', 'DividendPaid', 'RuleActivated', 'CorrectionRecorded', 'ModuleSwitchChanged', 'AccountAdded', 'AccountRoleGranted', 'AccountStatusChanged', 'OperatorHandover', 'PayrollPaid', 'PurchasePaid', 'LoanReceived', 'LoanRepaid', 'IpCapitalized', 'IpDisposed', 'EsopGranted', 'EsopExited', 'VirtualDividendPaid', 'InvestmentMade', 'CompanyInfoChanged', 'HandoverStarted', 'HandoverCompleted', 'ProfileIdentityUpdated', 'EmergencyCompleted', 'EmergencyContactUpdated', 'CapitalCallForfeited', 'EquityModeSet']);
function askOp() {
  return new Promise(res => {
    let d = document.getElementById('opModal');
    if (!d) {
      d = document.createElement('div'); d.id = 'opModal';
      d.style.cssText = 'position:fixed;inset:0;z-index:99998;background:rgba(0,0,0,.5);display:flex;align-items:center;justify-content:center';
      d.innerHTML = `<div class="panel" style="max-width:380px"><h3>重要操作二次认证</h3><p class="hint">请输入本人操作密码（防冒用/胁迫越权；操作员不可查看他人操作密码）</p><input id="opModalInput" type="password" placeholder="操作密码"><div class="row"><button id="opModalOk">确认</button><button class="ghost" id="opModalNo">取消</button></div></div>`;
      document.body.appendChild(d);
    }
    d.style.display = 'flex'; const inp = $('opModalInput'); inp.value = ''; inp.focus();
    $('opModalOk').onclick = () => { d.style.display = 'none'; res(inp.value); };
    $('opModalNo').onclick = () => { d.style.display = 'none'; res(null); };
  });
}
async function chgPwd() {
  try { await api('/api/my-password', 'POST', { oldPassword: $('acOld').value, newPassword: $('acNew').value }); $('acMsg').className = 'msg ok'; $('acMsg').textContent = '已修改，原会话失效，请重新登录。'; setTimeout(logout, 1500); }
  catch (e) { $('acMsg').className = 'msg err'; $('acMsg').textContent = e.message; }
}
async function chgOp() {
  try { await api('/api/my-op', 'POST', { loginPassword: $('acLogin').value, oldOp: $('acOldOp')?.value || '', newOp: $('acNewOp').value }); $('acOpMsg').className = 'msg ok'; $('acOpMsg').textContent = '操作密码已设置/修改（哈希存证）。'; openTab('account'); }
  catch (e) { $('acOpMsg').className = 'msg err'; $('acOpMsg').textContent = e.message; }
}
async function sendInvite() {
  try {
    const j = await api('/api/invite', 'POST', { userId: $('ivUser').value, kind: $('ivKind').value });
    $('ivSendMsg').className = 'msg ok'; $('ivSendMsg').textContent = '一次性链接（24小时）：' + location.origin + j.link + '（复制发送本人；操作员不可知密码）';
    openTab('org');
  } catch (e) { $('ivSendMsg').className = 'msg err'; $('ivSendMsg').textContent = e.message; }
}
function copyInvite(token) {
  const link = location.origin + '/#invite=' + token;
  (navigator.clipboard ? navigator.clipboard.writeText(link) : Promise.reject()).then(() => alert('链接已复制：' + link)).catch(() => prompt('复制以下链接发送本人：', link));
}
async function orgAccountsPanel() {
  const [as, iv] = await Promise.all([api('/api/accounts'), api('/api/invites')]);
  const RC = Object.fromEntries(ROLES);
  return `<div class="panel"><h3>账号与邀请链接（操作员只发链接，不能获知/代设密码）</h3>` +
    table([['username', '登录名'], ['display_name', '姓名'], ['role', '角色'], ['status', '状态'], ['has_op', '操作密码'], ['enabled', '启用'], ['frozen', '冻结']], as,
      { role: v => RC[v] || v, status: v => tag(v === 'Active' ? '已激活' : '待激活', { 已激活: 'ok', 待激活: 'warn' }), has_op: v => v ? '已设' : '未设', enabled: v => v ? '是' : '否', frozen: v => v ? '是' : '否' }) +
    `<div class="row"><input id="ivUser" placeholder="登录名"><select id="ivKind"><option value="reset_login">忘记登录密码</option><option value="reset_op">忘记操作密码</option><option value="activate">补发激活链接</option></select><button onclick="sendInvite()">生成一次性链接</button></div><p id="ivSendMsg" class="msg"></p>` +
    table([['user_id', '账号'], ['kind', '类型'], ['expires_at', '过期'], ['used', '已用'], ['token', '链接']], iv,
      { kind: v => ({ activate: '激活', reset_login: '重置登录密码', reset_op: '重置操作密码' })[v] || v, used: v => v ? '是' : '否', token: (v, r) => r.used ? '' : `<button class="ghost" onclick="copyInvite('${esc(v)}')">复制链接</button>` }) + `</div>`;
}
async function setSupEmail() {
  try { await evPost('SupervisionEmailSet', { email: $('grpEmail').value }, null, 'ngFile', 'ngMsg'); openTab('groups'); }
  catch (e) { $('ngMsg').className = 'msg err'; $('ngMsg').textContent = e.message; }
}
async function saveGroup() {
  try {
    await evPost('NotifyGroupConfigured', {
      groupId: $('ngId').value, name: $('ngName').value, kind: $('ngKind').value, department: $('ngDept').value,
      webhook: $('ngHook').value, enabled: $('ngOn').checked,
      bindings: $('ngBind').value.split(',').map(s => s.trim()).filter(Boolean)
    }, null, 'ngFile', 'ngMsg');
    openTab('groups');
  } catch (e) { $('ngMsg').className = 'msg err'; $('ngMsg').textContent = e.message; }
}
async function fileReport() {
  try { await evPost('ReportFiled', { reportId: $('rpId').value, category: $('rpCat').value, target: $('rpTarget').value, description: $('rpDesc').value, source: $('rpSrc').value }, null, 'rpFile', 'rpMsg'); openTab('report'); }
  catch (e) { $('rpMsg').className = 'msg err'; $('rpMsg').textContent = e.message; }
}
async function investReport() {
  try { await evPost('ReportInvestigated', { reportId: $('riId').value, findings: $('riFind').value }, null, 'riFile', 'riMsg'); openTab('report'); }
  catch (e) { $('riMsg').className = 'msg err'; $('riMsg').textContent = e.message; }
}
async function closeReport() {
  try { await evPost('ReportClosed', { reportId: $('rcId').value, outcome: $('rcOut').value, severity: $('rcSev').value, action: $('rcAct').value }, $('rcRes').value, 'rcFile', 'rcMsg'); openTab('report'); }
  catch (e) { $('rcMsg').className = 'msg err'; $('rcMsg').textContent = e.message; }
}
async function regIp() {
  try {
    await evPost('IpRegistered', {
      ipId: $('ipId').value, name: $('ipName').value, category: $('ipCat').value, regNo: $('ipNo').value,
      ownerParty: $('ipOwner').value, controller: $('ipCtrl').value, acquireMode: $('ipMode').value, acquireDate: $('ipAd').value,
      cost: +$('ipCost').value || 0, fees: +$('ipFees').value || 0, validUntil: $('ipVu').value, renewDate: $('ipRd').value
    }, null, 'ipFile', 'ipMsg');
    openTab('ip');
  } catch (e) { $('ipMsg').className = 'msg err'; $('ipMsg').textContent = e.message; }
}
async function ipRecord() {
  try { await evPost('IpRecordAdded', { ipId: $('irId').value, kind: $('irKind').value, detail: irCollect() }, null, 'irFile', 'irMsg'); openTab('ip'); }
  catch (e) { $('irMsg').className = 'msg err'; $('irMsg').textContent = e.message; }
}
function ipValueForm() {
  const id = prompt('产权编号：'); if (!id) return;
  const v = prompt('评估价值：'); if (v === null) return;
  const rep = prompt('评估报告引用：'); if (!rep) return;
  const f = $('irFile').files[0];
  if (!f) { $('irMsg').className = 'msg err'; $('irMsg').textContent = '请先选择依据附件'; return; }
  const fd = new FormData(); fd.append('file', f);
  fetch('/api/evidence', { method: 'POST', headers: { 'Authorization': 'Bearer ' + TOKEN }, body: fd }).then(r => r.json()).then(j =>
    api('/api/events', 'POST', { type: 'IpValued', payload: { ipId: id, appraisedValue: +v, appraisalReport: rep }, evidence: [{ name: j.fileName, hash: j.hash }] }))
    .then(() => openTab('ip')).catch(e => { $('irMsg').className = 'msg err'; $('irMsg').textContent = e.message; });
}
async function ipCap() {
  try {
    await evPost('IpCapitalized', {
      ipId: $('icIp').value, cost: +$('icCost').value || 0, lifeMonths: +$('icLife').value || 0, payMode: $('icPay').value,
      criteria: { identifiable: $('icC1').checked, economicBenefits: $('icC2').checked, costReliable: $('icC3').checked }
    }, null, 'icFile', 'iaMsg');
    openTab('ip');
  } catch (e) { $('iaMsg').className = 'msg err'; $('iaMsg').textContent = e.message; }
}
async function ipAmort() {
  try { await evPost('IpAmortizationRun', { period: $('iaPeriod').value }, null, 'iaFile', 'iaMsg'); openTab('ip'); }
  catch (e) { $('iaMsg').className = 'msg err'; $('iaMsg').textContent = e.message; }
}
async function ipImpair() {
  try { await evPost('IpImpaired', { assetId: $('iiId').value, amount: +$('iiAmt').value || 0 }, null, 'iaFile', 'iaMsg'); openTab('ip'); }
  catch (e) { $('iaMsg').className = 'msg err'; $('iaMsg').textContent = e.message; }
}
async function ipDispose() {
  try { await evPost('IpDisposed', { assetId: $('idId').value, proceeds: +$('idProc').value || 0 }, null, 'iaFile', 'iaMsg'); openTab('ip'); }
  catch (e) { $('iaMsg').className = 'msg err'; $('iaMsg').textContent = e.message; }
}
async function esopApply() {
  try {
    await evPost('EsopApplied', {
      planId: $('esId').value, employeeId: $('esEm').value, form: $('esForm').value, origin: $('esOrigin').value,
      quantity: +$('esQty').value || 0, ratio: +$('esRatio').value || 0, price: +$('esPrice').value || 0,
      platformParty: $('esPP').value, vesting: (() => { const v = {}; if ($('esVy').value !== '') v.serviceYears = Number($('esVy').value); if ($('esKpi').value.trim()) v.kpi = $('esKpi').value.trim(); return v; })()
    }, null, 'esFile', 'esMsg');
    openTab('esop');
  } catch (e) { $('esMsg').className = 'msg err'; $('esMsg').textContent = e.message; }
}
async function esopReview() {
  try { await evPost('EsopReviewed', { planId: $('erId').value, result: $('erRes').value, review: $('erTxt').value }, null, 'erFile', 'esMsg'); openTab('esop'); }
  catch (e) { $('esMsg').className = 'msg err'; $('esMsg').textContent = e.message; }
}
async function esopGrant() {
  try {
    await evPost('EsopGranted', {
      planId: $('egId').value, confirmRef: $('egConfirm').value, fromParty: $('egFrom').value,
      contractId: $('egContract').value, price: +$('egPrice').value || 0
    }, $('egRes').value, 'egFile', 'egMsg');
    openTab('esop');
  } catch (e) { $('egMsg').className = 'msg err'; $('egMsg').textContent = e.message; }
}
async function esopVest() {
  try { await evPost('EsopVested', { planId: $('evId').value, quantity: +$('evQty').value || 0, fairValue: +$('evFv').value || 0, conditionsMet: $('evMet').checked }, null, 'evFile', 'exMsg'); openTab('esop'); }
  catch (e) { $('exMsg').className = 'msg err'; $('exMsg').textContent = e.message; }
}
async function esopExercise() {
  try { await evPost('EsopExercised', { planId: $('exId').value, quantity: +$('exQty').value || 0 }, $('exRes').value, 'exFile', 'exMsg'); openTab('esop'); }
  catch (e) { $('exMsg').className = 'msg err'; $('exMsg').textContent = e.message; }
}
async function esopExit() {
  try { await evPost('EsopExited', { planId: $('eeId').value, capitalAmount: +$('eeCap').value || 0 }, $('eeRes').value, 'eeFile', 'exMsg'); openTab('esop'); }
  catch (e) { $('exMsg').className = 'msg err'; $('exMsg').textContent = e.message; }
}
async function vdDeclare() {
  try { await evPost('VirtualDividendDeclared', { dividendId: $('vdId').value, planId: $('vdPlan').value, amount: +$('vdAmt').value || 0 }, $('vdRes').value, 'vdFile', 'vdMsg'); openTab('esop'); }
  catch (e) { $('vdMsg').className = 'msg err'; $('vdMsg').textContent = e.message; }
}
async function vpPaid() {
  try { await evPost('VirtualDividendPaid', { dividendId: $('vpId').value, amount: +$('vpAmt').value || 0 }, null, 'vpFile', 'vdMsg'); openTab('esop'); }
  catch (e) { $('vdMsg').className = 'msg err'; $('vdMsg').textContent = e.message; }
}
async function esopPos() {
  try {
    const j = await api('/api/esop-positions?employeeId=' + encodeURIComponent($('epEm').value));
    $('epBox').innerHTML = `<p class="hint">${esc(j.note)}</p>` + table([['plan_id', '计划'], ['form', '形式'], ['status', '状态'], ['granted_qty', '授予'], ['vested_qty', '归属'], ['exercised_qty', '行权']], j.plans, {}) + `<p class="muted">实股（直接/增资）：` + esc(human(j.direct)) + `</p>`;
  } catch (e) { $('epBox').innerHTML = `<p class="msg err">${esc(e.message)}</p>`; }
}
async function regDevice() {
  try { await evPost('DeviceRegistered', { deviceId: $('dvId').value, name: $('dvName').value, adapter: $('dvAd').value, department: $('dvDept').value }, null, 'dvFile', 'dvMsg'); openTab('scan'); }
  catch (e) { $('dvMsg').className = 'msg err'; $('dvMsg').textContent = e.message; }
}
async function getSecret() {
  try { const j = await api('/api/device-secret?deviceId=' + encodeURIComponent($('dvSecId').value)); $('dvSec').textContent = '密钥：' + j.secret + '（仅显示一次，请配置到桥接器）'; }
  catch (e) { $('dvSec').textContent = e.message; }
}
async function rotateSecret() {
  try { const j = await api('/api/device-secret/rotate?deviceId=' + encodeURIComponent($('dvSecId').value), 'POST'); $('dvSec').textContent = '新密钥：' + j.secret + '（旧钥已作废；仅显示一次，请重新配置桥接器）'; }
  catch (e) { $('dvSec').textContent = e.message; }
}
async function makePacket() {
  try { await evPost('ScanPacketCreated', { packetId: $('pkId').value, kind: $('pkKind').value, refId: $('pkRef').value, payload: pkCollect() }, null, 'pkFile', 'pkMsg'); openTab('scan'); }
  catch (e) { $('pkMsg').className = 'msg err'; $('pkMsg').textContent = e.message; }
}
async function printLabel() {
  const id = prompt('业务包编号：'); if (!id) return;
  const pk = (await api('/api/scan-packets')).find(x => x.packet_id === id);
  if (!pk) { alert('业务包不存在'); return; }
  const w = window.open('', '_blank');
  w.document.write(`<html><head><title>标签 ${esc(pk.packet_id)}</title><style>body{font-family:monospace;padding:24px} .bc{font-size:22px;letter-spacing:1px;border:2px solid #000;padding:10px;margin:12px 0} table{border-collapse:collapse} td{border:1px solid #999;padding:4px 8px;font-size:12px}</style></head><body><h3>玄铁栈道 EquiLedger 业务标签</h3><div class="bc">${esc(pk.barcode)}</div><p>条码字符串请用标签软件/打印机驱动按 Code128 生成图形（常见扫描仪均可识读）；扫码后系统验真查重自动入账。</p><table>${Object.entries(pk.payload || {}).map(([k, v]) => `<tr><td>${esc(cnKey(k))}</td><td>${esc(typeof v === 'object' ? human(v) : String(v))}</td></tr>`).join('')}<tr><td>标签编号</td><td>${esc(pk.packet_id)}</td></tr></table></body></html>`);
  w.document.close(); w.print();
}
async function testScan() {
  try {
    const ts = String(Math.floor(Date.now() / 1000));
    const barcode = $('scCode').value;
    const key = await crypto.subtle.importKey('raw', new TextEncoder().encode($('scSec').value), { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']);
    const sig = await crypto.subtle.sign('HMAC', key, new TextEncoder().encode(ts + '|' + barcode));
    const hex = [...new Uint8Array(sig)].map(b => b.toString(16).padStart(2, '0')).join('');
    const r = await fetch('/api/scan', { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-Device-Id': $('scDev').value, 'X-Device-Ts': ts, 'X-Device-Sign': hex }, body: JSON.stringify({ barcode }) });
    const j = await r.json();
    $('scMsg').className = r.ok ? 'msg ok' : 'msg err';
    $('scMsg').textContent = `${j.result}${j.error ? '：' + j.error : ''}（事件 ${ (j.eventIds || []).length } 条）`;
    if (r.ok) openTab('scan');
  } catch (e) { $('scMsg').className = 'msg err'; $('scMsg').textContent = e.message; }
}
async function resolveReview() {
  try {
    const j = await api('/api/scan-reviews/resolve', 'POST', { reviewId: $('rvId').value, result: $('rvRes').value });
    if (j.error) throw new Error(j.error);
    openTab('scan');
  } catch (e) { $('rvMsg').className = 'msg err'; $('rvMsg').textContent = e.message; }
}
async function submitEvent() {
  try {
    const type = $('evType').value;
    if (CRIT.has(type) && !$('evOp').value) { $('evResult').className = 'msg err'; $('evResult').textContent = '重要操作需填写本人操作密码（二次认证）'; return; }
    const j = await api('/api/events', 'POST', { type, resolutionNo: $('evRes').value || null, payload: evCollect(), evidence: evEvidence, opSecret: CRIT.has(type) ? $('evOp').value : undefined });
    $('evResult').className = 'msg ok'; $('evResult').textContent = `已入链 seq=${j.seq}\n哈希 ${j.hash}`;
    $('evImpacts').innerHTML = '<h3>影响清单（自动传播，不可挑选）</h3>' + (j.impacts || []).map(i => `<div class="deriv">${esc(i)}</div>`).join('');
    evEvidence = []; $('evList').innerHTML = '';
  } catch (e) { $('evResult').className = 'msg err'; $('evResult').textContent = '拒绝：' + e.message + '\n（越权/违规尝试已告警入链）'; }
}
async function refuse() {
  const detail = prompt('描述违规指令（将作为举报依据入链，直达监事与全体股东）：'); if (!detail) return;
  await api('/api/events', 'POST', { type: 'SecurityAlert', payload: { kind: 'OperatorRefusal', detail: { instruction: detail } }, evidence: evEvidence });
  alert('已拒绝并留痕，直达监事与全体股东。');
}
async function doVerify() {
  $('verifyResult').innerHTML = '<p class="hint">全量重放校验中…</p>';
  const r = await api('/api/verify');
  $('verifyResult').innerHTML = r.ok
    ? `<div class="panel"><h2 style="color:var(--acc)">账本完整 ✅</h2><p>事件 ${r.eventsChecked} 条 · 哈希链连续 · 签名有效 · 投影与事件流重放逐表一致（误差 0.00）</p></div>`
    : `<div class="panel"><h2 style="color:var(--err)">存在异常 ❌</h2>${humanHtml(r)}<p class="hint">验真只读、不改正式数据。确认异常属投影被直改/漂移后，由操作员显式修复（单事务原子重放，失败自动回滚）。</p><button onclick="doRepair()">显式修复（操作员）</button></div>`;
}
async function doRepair() {
  if (!confirm('修复将按事件流单事务原子重建正式投影（失败自动回滚）。继续？')) return;
  $('verifyResult').innerHTML = '<p class="hint">修复中…</p>';
  try { const j = await api('/api/verify/repair?confirm=true', 'POST'); $('verifyResult').innerHTML = j.ok ? '<div class="panel"><h2 style="color:var(--acc)">修复完成 ✅</h2><p>请再次验真确认误差 0.00。</p></div>' : humanHtml(j); }
  catch (e) { $('verifyResult').innerHTML = '<p class="msg err">' + e.message + '</p>'; }
}
async function exportPkg() {
  const pkg = await api('/api/evidence-package');
  const blob = new Blob([JSON.stringify(pkg, null, 2)], { type: 'application/json' });
  const a = document.createElement('a'); a.href = URL.createObjectURL(blob); a.download = 'equiledger-evidence-package.json'; a.click();
}
async function doAnchor() { const j = await api('/api/anchor', 'POST', {}); alert(j.note); }
async function saveTaxProfile() {
  const payload = {};
  const put = (k, id) => { const v = $(id).value.trim(); if (v !== '') payload[k] = isNaN(+v) || $(id).type !== 'number' ? v : +v; };
  put('vatTaxpayerType', 'tpVat'); put('vatPeriod', 'tpPeriod'); put('regionZone', 'tpZone'); put('regionProvince', 'tpProv'); put('regionCity', 'tpCity');
  put('invoiceQuota', 'tpQuota'); put('establishedDate', 'tpEst'); put('contributionDeadline', 'tpCd');
  if (!Object.keys(payload).length) { alert('未填写任何变更项'); return; }
  try { const j = await api('/api/events', 'POST', { type: 'CompanyTaxProfileSet', payload, evidence: [] }); alert('已入链 seq=' + j.seq); openTab('fin'); }
  catch (e) { alert('拒绝：' + e.message); }
}
async function runComplianceCalendar() {
  try { const j = await api('/api/events', 'POST', { type: 'ComplianceCalendarRun', payload: {}, evidence: [] }); alert('合规日历已运行，seq=' + j.seq + '；到期待办见下方列表'); openTab('fin'); }
  catch (e) { alert('拒绝：' + e.message); }
}
async function runVatGeneral(period) {
  const t = prompt('本期进项转出金额（无则填0）：', '0'); if (t === null) return;
  try { const j = await api('/api/events', 'POST', { type: 'VatGeneralDeclared', payload: { period, transferOut: +t || 0 }, evidence: [] }); alert('结算已入链 seq=' + j.seq + '：' + (j.impacts || []).join('；')); openTab('fin'); }
  catch (e) { alert('拒绝：' + e.message); }
}
async function estimateCreditRefund(period) {
  const q = `period=${encodeURIComponent(period)}&industry=${$('crIndustry').value}&grade=${$('crGrade').value}&sixMonths=${$('crSix').value}&baseCredit=${encodeURIComponent($('crBase').value || '0')}`;
  const r = await api('/api/vat-credit-refund?' + q);
  $('crResult').innerHTML = `<p>期末留抵 ${money(r.endingCredit)} − 基期留抵 ${money(r.baseCredit)} = 增量 ${money(r.increment)} → <b>可退测算 ${money(r.refundable)}</b></p>`
    + table([['Step', '步骤'], ['Formula', '算式'], ['Value', '金额'], ['Policy', '依据']], r.rows, { Value: money })
    + `<p class="hint">${esc(r.note)}</p>`;
}

// ---------- 开发者信息（部署时修改此处；二维码图片放 web/dev-wechat-qr.png） ----------
const DEVELOPER = { name: 'XTZDDJ', wechat: 'XTZDDJ', qq: '248197309 / 68822685', email: 'admin@djkz.top', qr: '/dev-wechat-qr.png' };
function showDev() {
  $('modalTitle').textContent = '关于 / 开发者';
  $('modalBody').innerHTML = `<p>玄铁栈道 EquiLedger · 企业智能计算治理系统 <b data-ver>v${esc(EQU_VERSION)}</b></p>
    <p>开发者：<b>${esc(DEVELOPER.name)}</b></p>
    <p>微信：<button class="ghost" onclick="showWechatQR()">${esc(DEVELOPER.wechat)}（点击显示二维码）</button></p>
    <p>QQ：${esc(DEVELOPER.qq)}</p>
    <p>邮箱：${esc(DEVELOPER.email)}</p>
    <p class="hint">版权所有 © 2026 ${esc(DEVELOPER.name)}。保留开发者署名是商业授权条件；移除或篡改署名即授权终止并构成侵权。</p>`;
  $('modal').style.display = 'flex';
}
function showWechatQR() {
  $('modalTitle').textContent = '微信二维码';
  $('modalBody').innerHTML = `<img src="${DEVELOPER.qr}" style="max-width:280px;display:block;margin:0 auto" onerror="this.outerHTML='<p class=hint>二维码图片尚未配置：请将微信二维码图片命名为 dev-wechat-qr.png 放入 web/ 目录后重新构建。</p>'"><p class="hint" style="text-align:center">微信号：${esc(DEVELOPER.wechat)}</p>`;
  $('modal').style.display = 'flex';
}

// 赞助档位：须与开发者微信赞赏码里设置的固定金额一致；改赞赏码时同步修改此处。
const SPONSOR_TIERS = [10, 20, 50, 100, 200];
let SP_TIER = 0;
async function showSponsor() {
  $('modalTitle').textContent = '赞助开发';
  $('modalBody').innerHTML = `
    <p style="text-align:center;font-weight:600">赞助鼓励开发者把本项目更加完善</p>
    <img src="/dev-sponsor-qr.png" style="max-width:240px;display:block;margin:0 auto" onerror="this.outerHTML='<p class=hint>赞赏码尚未配置：请将微信赞赏码图片命名为 dev-sponsor-qr.png 放入 web/ 目录后重新构建。</p>'">
    <p class="hint" style="text-align:center">微信扫码赞助（固定档位）。付款后请填写下表登记上墙。</p>
    <div class="sponsor-tiers">${SPONSOR_TIERS.map(t => `<button class="ghost" onclick="pickTier(this,${t})">¥${t}</button>`).join('')}</div>
    <label>姓名/习惯名称 <input id="spName" maxlength="40" placeholder="将显示在赞助墙"></label>
    <label>留言（可选） <input id="spMsg" maxlength="100" placeholder="给开发者的一句话"></label>
    <label>付款截图（可选，供开发者对账） <input id="spProof" type="file" accept="image/*"></label>
    <button onclick="submitSponsor()">登记上墙</button>
    <p class="hint">金额为赞助人自报（赞赏码固定档位），开发者凭截图定期对账。赞助墙只增不改+哈希链，不可篡改删除，且与贵公司业务账本完全独立、互不影响。</p>
    <div class="sponsor-wall"><div id="spWall" class="sponsor-scroll"></div></div>
    <p class="hint" id="spTotal"></p>`;
  $('modal').style.display = 'flex';
  SP_TIER = 0;
  await loadSponsors();
}
function pickTier(btn, t) {
  document.querySelectorAll('.sponsor-tiers button').forEach(b => b.classList.remove('picked'));
  btn.classList.add('picked'); SP_TIER = t;
}
async function loadSponsors() {
  const d = await (await fetch('/api/sponsors')).json();
  const items = d.items || [];
  const html = items.map(s => `<div class="sponsor-item">${esc(s.name)} 赞助 ¥${s.amount}${s.message ? ' · ' + esc(s.message) : ''}${s.proofHash ? '（附截图）' : ''}</div>`).join('') || '<div class="sponsor-item">还没有赞助记录，来做第一位鼓励者。</div>';
  $('spWall').innerHTML = html + html;
  $('spTotal').textContent = `累计赞助 ${items.length} 笔 · 合计 ¥${d.total}`;
}
async function submitSponsor() {
  const name = $('spName').value.trim();
  if (!name) return alert('请填写姓名/习惯名称');
  if (!SP_TIER) return alert('请先选择赞助档位');
  let proof = null;
  const f = $('spProof').files[0];
  if (f) {
    const fd = new FormData(); fd.append('file', f);
    const up = await fetch('/api/sponsor-proof', { method: 'POST', body: fd });
    if (!up.ok) return alert('截图上传失败');
    proof = (await up.json()).hash;
  }
  const r = await fetch('/api/sponsors', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ name, amount: SP_TIER, message: $('spMsg').value.trim(), proofHash: proof }) });
  if (!r.ok) return alert((await r.json()).error || '登记失败');
  alert('感谢赞助！已登记上墙。');
  await loadSponsors();
}

const TEMPLATES = {
  InvoiceRegistered: { invoiceId: '', invoiceNo: '', direction: 'Input', kind: '数电专票', counterparty: '', itemName: '', taxClassCode: '', amount: 0, taxRate: 0.13, taxAmount: 0, issuedOn: '', period: '', links: { orderId: '', poNo: '', contractId: '', flowId: '', waybillNo: '' }, fileHash: '', fileName: '' },
  InvoiceVerified: { invoiceId: '', verifyStatus: 'Verified', reference: '' },
  InvoiceUsageConfirmed: { invoiceId: '', bookConfirmed: true },
  InvoiceRedFlushed: { blueId: '', redInvoiceNo: '', confirmNo: '', reason: '' },
  InvoiceRedConfirmed: { blueId: '', confirmNo: '' },
  ComplianceFiled: { kind: 'AnnualReport', refYear: 2026, refId: '', detail: {} },
  CapitalCallIssued: { callId: '', partyId: '', amount: 0, graceDays: 60 },
  CapitalCallForfeited: { callId: '' },
  CompanyDormant: { dormantUntil: '' },
  CompanyResume: {},
  ContractTemplateSaved: { templateId: '', name: '', category: 'Labor', body: '', variables: [{ name: 'partyA', label: '甲方名称' }], legalNotes: '' },
  EquityModeSet: { mode: 'Percent', absolute: {} },
  ResolutionRecorded: { resolutionNo: 'RES-2026-001', title: '事项', kind: 'Bonus', params: { employeeId: 'e1', amount: 2000 }, votes: [{ partyId: 'alice', approve: true }], passed: true },
  ResolutionProposed: { resolutionNo: 'RES-2026-002', title: '议案', kind: 'PayrollChange', body: 'Shareholders', params: { subjectParty: 'alice' } },
  SealRegistered: { name: '公司法定名称章', kind: 'Legal', imageHash: '印模图像哈希', certIssuer: '证书颁发机构', certSerial: '证书序列号', certValidFrom: '2026-01-01', certValidTo: '2029-01-01', certHash: '证书文件哈希', scope: '使用范围', restrictions: '使用限制', authorizedUsers: ['op'] },
  SealActivated: { sealId: 'SL…', name: '印章名称', kind: 'Legal' },
  SealSuspended: { sealId: 'SL…', reason: '停用原因' },
  SealRevoked: { sealId: 'SL…', name: '印章名称', kind: 'Legal', reason: '撤销原因' },
  SealStamped: { sealId: 'SL…', docRef: '文件编号', docHash: '文件哈希', docVersion: '文件版本', purpose: '用印用途' },
  SignatureRecorded: { docType: 'Contract', docRef: '文件编号', docVersion: '版本', docHash: '文件哈希', method: 'Handwrite', opinion: 'Approve', signatureHash: '签名哈希', certRef: '', consent: false, route: 'Internal' },
  PasskeyRegistered: { credentialId: '凭据ID', publicKey: '公钥', userId: '本人' },
  PasskeyRemoved: { credentialId: '凭据ID', userId: '本人' },
  ResolutionComment: { resolutionNo: 'RES-2026-002', comment: '质询或意见内容', role: 'Supervisor' },
  CapitalPaidIn: { partyId: 'alice', amount: 600000, premium: 0 },
  RevenueRecorded: { amount: 1000000, customer: '客户X', taxRate: 0.13 },
  ExpenseRecorded: { amount: 3000, category: '办公', payee: '供应商A', payeeAccount: '6222000011112222' },
  RuleActivated: { ruleId: 'wage-e1', kind: 'Payroll.Standard', subject: 'e1', params: { monthly: 8000 } },
  ContractSigned: { contractId: 'CT-001', category: '人事类', contractType: '劳动合同', parties: ['e1'], secrecy: 'Restricted', docHash: '填写上传依据的哈希', clauses: [], supplementOf: '', renewalOf: '' },
  ContractMilestonePerformed: { contractId: 'CT-001', milestone: '交付验收合格', performedOn: '2026-12-09', amount: 0 },
  ContractArchived: { contractId: 'CT-001' },
  DonationMade: { donationId: 'DN-001', recipient: '××慈善基金会', channel: 'PublicWelfareOrg', amount: 10000, donatedOn: '2026-12-09', receiptNo: '填写公益事业捐赠票据号', purpose: '救灾/助学等公益用途' },
  TaxPolicyFetched: { policyId: 'TP-CIT-2026', kind: 'CIT', title: '小微企业所得税优惠', sourceUrl: '政策原文链接', params: { rate: 0.20 } },
  TaxPolicyActivated: { policyId: 'TP-CIT-2026' },
  CompanyTaxProfileSet: { vatTaxpayerType: 'SmallScale', vatPeriod: 'Month', regionProvince: '河南省', regionCity: '南阳', regionZone: 'Urban', invoiceQuota: 100000, establishedDate: '2026-01-01', contributionDeadline: '2030-12-31', accountingStandard: 'SmallEnterprise', registrationLiaison: '张三' },
  ComplianceCalendarRun: {},
  VatGeneralDeclared: { period: '2026-12', transferOut: 0 },
  EmployeeHired: { employeeId: 'e1', partyId: 'e1', name: '张三', position: '工程师', hireDate: '2026-11-01', contractId: 'CT-001', gender: '男', age: 28, department: '技术部', skills: 'Java/运维', salaryType: 'Fixed', baseSalary: 8000, siStatus: '办理中', bankAccount: '6222000011112222（银行代发收款账号）', bankName: '开户行（可选）', emergencyContact: '家属电话（可选）' },
  PayrollRun: { period: '2026-11' },
  PayrollPaid: { period: '2026-11', totalAmount: 6552 },
  FixedAssetAcquired: { assetId: 'FA-01', name: '服务器', category: '电子设备', cost: 120000, residualRate: 0, lifeMonths: 120, acquiredDate: '2026-11-01', department: '技术部', location: '机房' },
  FixedAssetDepreciationRun: { period: '2026-11' },
  FixedAssetDisposed: { assetId: 'FA-01', disposalDate: '2026-12-01', proceeds: 50000 },
  MaterialDefined: { materialId: 'M1', name: '钢材', unit: '件', spec: 'Q235', category: 'raw', safetyStock: 10 },
  WarehouseDefined: { warehouseId: 'WH1', name: '主仓', location: '一号库' },
  StockReceived: { materialId: 'M1', warehouse: 'WH1', qty: 100, unitCost: 10, paid: false, supplier: '供应商A', memo: '采购入库' },
  StockIssued: { materialId: 'M1', warehouse: 'WH1', qty: 30, purpose: 'sale' },
  StockCounted: { materialId: 'M1', warehouse: 'WH1', countedQty: 68, reason: '月度盘点' },
  EquipmentRegistered: { equipId: 'EQ1', name: '切割机', type: '加工', location: '车间', status: 'Idle', capacityPerDay: 5, linkedAssetId: '' },
  ProductionOrderCreated: { orderNo: 'PO-1', productMaterialId: 'P1', qty: 10, bom: [{ materialId: 'M1', qtyPer: 2 }], equipmentId: 'EQ1', plannedStart: '2026-11-01', plannedEnd: '2026-11-30' },
  ProductionCompleted: { orderNo: 'PO-1', completedQty: 10, warehouse: 'WH1' },
  PurchaseRequested: { reqNo: 'PR-1', department: '生产部', items: [{ materialId: 'M1', qty: 100 }], reason: '生产备料' },
  PurchaseApproved: { reqNo: 'PR-1', approvedAmount: 1200 },
  PurchaseOrderCreated: { poNo: 'PO-B1', reqNo: 'PR-1', supplier: '供应商A', items: [{ materialId: 'M1', qty: 100, unitPrice: 10, taxRate: 0.13 }], expectedDate: '2026-12-10' },
  PurchaseDelivered: { deliveryNo: 'DL-1', poNo: 'PO-B1', items: [{ materialId: 'M1', qty: 100 }], deliveredDate: '2026-12-08' },
  PurchaseInspected: { inspectionNo: 'IN-1', deliveryNo: 'DL-1', poNo: 'PO-B1', warehouse: 'WH1', inspector: '操建国', accepted: [{ materialId: 'M1', qty: 100, unitPrice: 10, taxRate: 0.13 }], rejected: [] },
  PurchasePaymentApproved: { poNo: 'PO-B1', amount: 1130 },
  PurchasePaid: { poNo: 'PO-B1', amount: 1130, receiptHash: '回单哈希' },
  LoanReceived: { loanId: 'LN-1', lender: '某银行', principal: 100000, annualRate: 0.06, termMonths: 12, startDate: '2026-11-01' },
  LoanInterestAccrued: { loanId: 'LN-1', period: '2026-11', amount: 500 },
  LoanRepaid: { loanId: 'LN-1', principalPart: 20000, interestPart: 500 },
  TaxReturnFiled: { period: '2026-11', kind: 'VAT', amount: 0, detail: {} },
  TaxPaid: { period: '2026-11', kind: 'VAT', amount: 0 },
  NotifyGroupConfigured: { groupId: 'G-BOARD', name: '董事会群', kind: 'board', department: '', webhook: 'https://qyapi.weixin.qq.com/cgi-bin/webhook/send?key=示例', enabled: true, bindings: ['ResolutionRecorded', 'PurchasePaymentApproved', 'LoanRepaid', 'PeriodClosed'] },
  ReportFiled: { reportId: 'RP-1', category: 'Embezzlement', target: '张三', description: '监管邮箱转来线索：疑似挪用备用金', source: 'Mailbox' },
  ReportInvestigated: { reportId: 'RP-1', findings: '调取银行流水与凭证，核实挪用事实/或证据不足' },
  ReportClosed: { reportId: 'RP-1', outcome: 'Substantiated', severity: 'Serious', action: '追偿+移送司法/整改' },
  SupervisionEmailSet: { email: 'supervision@company.com' },
  IpRegistered: { ipId: 'IP-1', name: '玄铁栈道治理系统软件', category: 'Copyright', regNo: '软著登字第X号', ownerParty: 'p-company', controller: '本公司', acquireMode: '自研', acquireDate: '2026-01-01', cost: 80000, fees: 3000, validUntil: '2076-01-01', renewDate: '' },
  IpRecordAdded: { ipId: 'IP-1', kind: 'License', detail: { counterparty: 'p-client', amount: 50000, scope: '非独占许可' } },
  IpValued: { ipId: 'IP-1', appraisedValue: 3000000, appraisalReport: 'EV-2026-01' },
  IpCapitalized: { ipId: 'IP-1', cost: 80000, lifeMonths: 120, payMode: 'Bank', criteria: { identifiable: true, economicBenefits: true, costReliable: true } },
  IpAmortizationRun: { period: '2026-11' },
  IpImpaired: { assetId: 'IA-1', amount: 10000 },
  IpDisposed: { assetId: 'IA-1', proceeds: 50000 },
  EsopApplied: { planId: 'ESOP-1', employeeId: 'e1', form: 'Option', origin: 'CompanyGrant', quantity: 10000, price: 1, vesting: { serviceYears: 3 } },
  EsopReviewed: { planId: 'ESOP-1', result: 'Approved', review: '章程与股东决议合规，资格通过' },
  EsopGranted: { planId: 'ESOP-1', confirmRef: 'CONF-1', fromParty: '', contractId: '', price: 0 },
  EsopVested: { planId: 'ESOP-1', quantity: 4000, fairValue: 2, conditionsMet: true },
  EsopExercised: { planId: 'ESOP-1', quantity: 4000 },
  EsopExited: { planId: 'ESOP-1', capitalAmount: 0 },
  VirtualDividendDeclared: { dividendId: 'VD-1', planId: 'ESOP-V', amount: 20000 },
  VirtualDividendPaid: { dividendId: 'VD-1', amount: 20000 },
  DeviceRegistered: { deviceId: 'DEV-01', name: '车间扫码枪', adapter: 'usb', department: '生产部' },
  ScanPacketCreated: { packetId: 'PK-1', kind: 'ProductionPack', refId: 'PO-1', payload: { orderNo: 'PO-1', completedQty: 10, warehouse: 'w1', employeeId: 'e1', process: 'PR-A' } },
  QualityInspected: { qcId: 'QC-1', batch: 'B-1', product: 'p1', inspector: 'e2', standard: 'GB/T-X', result: 'Pass', qty: 10, orderNo: 'PO-1', warehouse: 'w1', employeeId: 'e1', process: 'PR-A' },
  LogisticsScanned: { tracking: 'SF-1', stage: 'Ship', batch: 'B-1' },
  SalesScanned: { orderId: 'SO-9', customer: '客户A', amount: 5000, materialId: 'p1', warehouse: 'w1', qty: 2, employeeId: 'e1' },
  EmployeeShareSubscription: { employeeId: 'E1', subscribed: 100000 },
  EmployeeShareGranted: { employeeId: 'E1', capitalAmount: 50000, source: 'ShareholderGift', fromParty: 'alice' },
  BonusGranted: { employeeId: 'e1', amount: 2000, reason: '月度突出贡献', period: '2026-11' },
  EmployeeLeft: { employeeId: 'e1', leaveDate: '2026-11-30', reason: 'MutualTermination', remainingLeaveDays: 5, selfConfirmed: true },
  ShareSubscription: { partyId: 'carol', partyName: '股东丙', subscribed: 100000, targetRatio: 0, contractId: 'CT-002' },
  ShareTransfer: { fromParty: 'bob', toParty: 'carol', toName: '股东丙', capitalAmount: 100000, price: 150000, contractId: 'CT-003' },
  ShareExit: { partyId: 'bob', capitalAmount: 100000 },
  ShareholderDeceased: { partyId: 'bob' },
  DividendApproved: { planId: '在分红页查看候选稿编号' },
  DividendPaid: { planId: '方案编号' },
  SalesOrderConfirmed: { orderId: 'SO-1', customer: '客户Y', amount: 200000, employeeId: 'e1', taxRate: 0.13, materialId: '', warehouse: '', qty: 0 },
  CollectionReceived: { orderId: 'SO-1', amount: 200000 },
  BankFlowImported: { flows: [{ flowId: 'F1', direction: 'In', counterparty: '客户X', amount: 1000000, flowDate: '2026-11-20', refEventId: null }] },
  PeriodClosed: { period: '2026-11' },
  CorrectionRecorded: { targetEventId: '原事件ID', reason: '录入错误' },
  ModuleSwitchChanged: { moduleId: 'M16', targetState: 'Enabled' },
  InvestorQualified: { investorId: 'inv1', name: '投资人甲', proofHash: '资产证明哈希' },
  InvestmentReceived: { investorId: 'inv1', amount: 500000, subscribed: 100000, contractId: 'CT-INV', contractAmount: 500000 },
  InvestmentMade: { target: '子公司A', amount: 200000, method: 'cost', shareRatio: 0.6 },
  InvestmentReturnReceived: { target: '子公司A', amount: 30000 },
  RelationDeclared: { fromParty: 'alice', toParty: 'bob', relation: 'Spouse' },
  CompanyInfoChanged: { name: '新公司名称', industryTags: ['软件'] },
  OperatorHandover: { newOperatorUserId: 'backup-op' },
  TodoCompleted: { todoId: '待办编号' },
  LegalEntryAdded: { title: '事项名称（如：停车场收费纠纷应对）', keywords: '停车场 收费 纠纷', scenario: '什么情况下会遇到这件事', options: [{ label: '方案一', action: '具体怎么做', basis: '法律/政策依据' }], clauseTemplate: '可直接写入合同的条款文本（可空）' },
  AccountAdded: { username: 'newuser', displayName: '新成员', role: 'Shareholder', realName: '真实姓名', idNumber: '18位身份证号', partyId: 'newuser（股东填，与登录名一致）' },
  AccountRoleGranted: { userId: 'alice', role: 'Shareholder', basis: '自愿入股/公司邀请＋董事/股东线上决议编号' }
};
// ---------- 操作员友好表单：模板自动生成中文输入项，全程无代码 ----------
const PAY_CN = {
  invoiceId: '发票ID', invoiceNo: '发票号码', direction: '方向(Output销项/Input进项)', taxRate: '税率', taxAmount: '税额', issuedOn: '开票日期',
  blueId: '原蓝票ID', redInvoiceNo: '红字发票号码', confirmNo: '红字确认单编号', verifyStatus: '验真结论(Verified/Failed)', reference: '查验参考号',
  bookConfirmed: '已入账确认', callId: '催缴书编号', graceDays: '宽限天数(≥60)', dormantUntil: '歇业截止日', templateId: '模板编号', templateVersion: '模板版本',
  body: '模板正文', variables: '变量清单', legalNotes: '法律提示', mode: '计量模式(Percent/Absolute)', absolute: '绝对值金额表',
  refYear: '备案年度', refId: '备案引用号', detail: '备案明细', counterparty: '对方名称', itemName: '货物或服务名称', taxClassCode: '税收分类编码',
  reason: '红冲原因', smeCounterparty: '相对方是否中小企业',
  resolutionNo: '决议编号', title: '事项名称', kind: '类别', params: '批准参数', votes: '表决名单', passed: '是否通过', approve: '同意',
  partyId: '主体编号', partyName: '主体名称', amount: '金额', premium: '溢价', customer: '客户', category: '分类', payee: '收款方', payeeAccount: '收款账号',
  ruleId: '规则编号', subject: '适用对象', monthly: '月薪', contractId: '合同编号', contractType: '合同类型', parties: '签约方', secrecy: '密级', docHash: '依据哈希', clauses: '条款列表',
  employeeId: '员工编号', name: '名称', position: '岗位', hireDate: '入职日期', gender: '性别', age: '年龄', department: '部门', skills: '技能', salaryType: '薪资类型', baseSalary: '基本工资',
  siStatus: '社保状态', bankAccount: '银行账号', bankName: '开户行', emergencyContact: '紧急联系人', period: '期间(YYYY-MM)', totalAmount: '合计金额',
  assetId: '资产编号', residualRate: '残值率', lifeMonths: '使用寿命(月)', acquiredDate: '取得日期', location: '存放地点', disposalDate: '处置日期', proceeds: '处置收入',
  materialId: '物料编号', unit: '单位', spec: '规格', safetyStock: '安全库存', warehouseId: '仓库编号', warehouse: '仓库', qty: '数量', unitCost: '单位成本', paid: '是否已付', supplier: '供应商', memo: '备注',
  purpose: '用途', countedQty: '实盘数量', reason: '原因', equipId: '设备编号', type: '类型', status: '状态', capacityPerDay: '日产能', linkedAssetId: '关联资产',
  taxRate: '销项税率(一般纳税人必填13/9/6/0%)', vatTaxpayerType: '纳税人身份', vatPeriod: '小规模申报期', regionProvince: '省(营业执照)', regionCity: '市/县', regionZone: '地区档', invoiceQuota: '月开票额度', establishedDate: '成立日期', contributionDeadline: '认缴出资期限', accountingStandard: '会计准则', registrationLiaison: '登记联络员', dormantUntil: '歇业至', transferOut: '进项转出',
  orderNo: '订单号', productMaterialId: '产品物料', bom: '用料清单', qtyPer: '单件用量', equipmentId: '设备', plannedStart: '计划开始', plannedEnd: '计划完成', completedQty: '完成数量',
  reqNo: '申请单号', items: '明细行', approvedAmount: '批准金额', poNo: '采购单号', unitPrice: '单价', taxRate: '税率', expectedDate: '预计到货', deliveryNo: '送货单号', deliveredDate: '送货日期',
  inspectionNo: '验收单号', inspector: '验收人', accepted: '合格明细', rejected: '不合格明细', receiptHash: '回单哈希',
  loanId: '借款编号', lender: '出借方', principal: '本金', annualRate: '年利率', termMonths: '期限(月)', startDate: '起始日期', interestPart: '利息部分', principalPart: '本金部分', detail: '明细',
  groupId: '群编号', webhook: '群机器人地址', enabled: '启用', bindings: '推送事件', reportId: '举报编号', target: '对象', description: '情况描述', source: '线索来源', findings: '调查结论',
  outcome: '处理结论', severity: '严重程度', action: '处理措施', email: '邮箱',
  ipId: '产权编号', regNo: '登记号', ownerParty: '权利人', controller: '实际控制', acquireMode: '取得方式', acquireDate: '取得日期', cost: '成本', fees: '相关费用', validUntil: '有效期至', renewDate: '续费日',
  counterparty: '对方主体', scope: '范围说明', appraisedValue: '评估价值', appraisalReport: '评估报告', payMode: '付款方式', criteria: '确认条件', identifiable: '可辨认性', economicBenefits: '经济利益流入', costReliable: '成本可靠计量',
  planId: '方案编号', form: '形式', origin: '来源', quantity: '数量', price: '价格', vesting: '归属条件', serviceYears: '服务年限', result: '审核结果', review: '审核意见', confirmRef: '确认依据', fromParty: '转出方',
  fairValue: '公允价值', conditionsMet: '条件达成', capitalAmount: '注册资本额', dividendId: '分红编号',
  deviceId: '设备编号', adapter: '接口类型', packetId: '标签编号', refId: '关联编号', payload: '标签内容', process: '工序', qcId: '质检编号', batch: '批次', product: '产品', standard: '执行标准', tracking: '运单号', stage: '环节', orderId: '订单号',
  subscribed: '认缴额', leaveDate: '离职日期', remainingLeaveDays: '剩余年假', selfConfirmed: '本人确认', targetRatio: '目标比例', toParty: '受让方', toName: '受让方名称',
  flows: '流水明细', flowId: '流水号', direction: '收/支', flowDate: '流水日期', refEventId: '关联事件', targetEventId: '原事件编号', moduleId: '模块', targetState: '目标状态',
  investorId: '投资人编号', proofHash: '证明哈希', contractAmount: '合同金额', method: '核算方法', shareRatio: '持股比例', relation: '关系', newOperatorUserId: '新操作员账号', todoId: '待办编号',
  keywords: '关键词', scenario: '适用情形', options: '应对方案', label: '方案名', basis: '依据', clauseTemplate: '合同条款',
  username: '登录名', displayName: '显示名', role: '角色', password: '初始密码', realName: '真实姓名', idNumber: '身份证号', industryTags: '行业标签',
  body: '决策机构', comment: '质询/意见', by: '提出人', text: '内容', at: '时间', abstain: '弃权', voteKey: '表决身份'
};
const cnKey = k => PAY_CN[k] || BIZ_CN[k] || k;
function human(v) {
  if (v == null) return '';
  if (Array.isArray(v)) return v.map(x => (x && typeof x === 'object') ? human(x) : String(x)).join('；');
  if (typeof v === 'object') return Object.entries(v).map(([k, x]) => cnKey(k) + '：' + ((x && typeof x === 'object') ? human(x) : String(x))).join('；');
  return String(v);
}
function humanHtml(v) {
  if (v == null) return '<p class="hint">空</p>';
  if (Array.isArray(v)) return v.map((x, i) => `<div class="card"><h4>第${i + 1}项</h4>${humanHtml(x)}</div>`).join('') || '<p class="hint">无</p>';
  if (typeof v === 'object') return Object.entries(v).map(([k, x]) => `<div class="row"><b style="min-width:110px">${esc(cnKey(k))}</b><span style="flex:1">${(x && typeof x === 'object') ? humanHtml(x) : esc(String(x))}</span></div>`).join('');
  return esc(String(v));
}
function setPath(o, p, v) { const ks = p.split('.'); let t = o; ks.slice(0, -1).forEach(k => { t = t[k] = t[k] || {}; }); t[ks[ks.length - 1]] = v; }
const ARR_COLS = {
  votes: [['partyId', 'str'], ['approve', 'bool']], bom: [['materialId', 'str'], ['qtyPer', 'num']],
  items: [['materialId', 'str'], ['qty', 'num'], ['unitPrice', 'num'], ['taxRate', 'num']],
  accepted: [['materialId', 'str'], ['qty', 'num'], ['unitPrice', 'num'], ['taxRate', 'num']],
  rejected: [['materialId', 'str'], ['qty', 'num'], ['unitPrice', 'num'], ['taxRate', 'num']],
  flows: [['flowId', 'str'], ['direction', 'str'], ['counterparty', 'str'], ['amount', 'num'], ['flowDate', 'str'], ['refEventId', 'str']],
  options: [['label', 'str'], ['action', 'str'], ['basis', 'str']]
};
function evArrRow(p, row, cols) {
  return `<div class="row arrrow">` + cols.map(([k, t]) => t === 'bool'
    ? `<select data-k="${k}" data-t="bool" title="${cnKey(k)}"><option value="true"${row && row[k] === true ? ' selected' : ''}>是</option><option value="false"${row && row[k] === false ? ' selected' : ''}>否</option></select>`
    : `<input data-k="${k}" data-t="${t}" value="${esc(row && row[k] != null ? String(row[k]) : '')}" placeholder="${cnKey(k)}" style="flex:1">`).join('') + `<button class="ghost" onclick="this.parentNode.remove()">删行</button></div>`;
}
function evAddRow(p) {
  const box = document.querySelector(`#evFields [data-arr="${p}"] .arrrows`);
  const cols = ARR_COLS[p.split('.').pop()] || [['materialId', 'str'], ['qty', 'num']];
  box.insertAdjacentHTML('beforeend', evArrRow(p, {}, cols));
}
// 银行流水 CSV 导入：本机解析成明细行，无需任何手工录入（金额可带千分位/货币符号）
function evCsvSplit(line) {
  const out = []; let cur = '', q = false;
  for (let i = 0; i < line.length; i++) {
    const ch = line[i];
    if (q) { if (ch === '"') { if (line[i + 1] === '"') { cur += '"'; i++; } else q = false; } else cur += ch; }
    else if (ch === '"') q = true;
    else if (ch === ',' || ch === '\t') { out.push(cur); cur = ''; }
    else cur += ch;
  }
  out.push(cur); return out.map(s => s.trim());
}
function groupCard(k, lvl) {
  const pad = lvl * 18;
  if (!k.ok) return `<div class="panel m-card" style="margin-left:${pad}px"><h3>${esc(k.name)} <span class="tag err">不可用</span></h3><p class="hint">${esc(k.error || '')}</p></div>`;
  const s = k.snapshot || {};
  let h = `<div class="panel m-card" style="margin-left:${pad}px"><h3>${esc(k.name)} <span class="tag ok">在线</span>${k.kind === 'third' ? ' <span class="tag dim">第三方软件·只读</span>' : ''}${lvl ? ` <span class="tag dim">第${lvl + 1}层下级</span>` : ''}</h3>
    <p class="hint">${esc(k.baseUrl || '')} · 期间 ${esc(s.period)} · ${esc(s.company?.name || '')}（注册资本 ${money(s.company?.registeredCapital)}）</p>
    <div class="row"><span>总资产 ${money(s.totalAssets)}</span><span>净资产 ${money(s.totalEquity)}</span><span>本月净利 ${money(s.netProfit)}</span><span>在职员工 ${s.employeeCount}</span><span>未结待办 ${s.openTodos}</span><span>事件入链 ${s.eventCount}</span>${s.balanced ? '<span class="tag ok">资产=负债+权益</span>' : '<span class="tag err">不平衡！</span>'}</div>
    ${(s.shareholders || []).length ? table([['name', '股东'], ['ratio', '持股比例'], ['status', '状态']], s.shareholders, { ratio: v => (v * 100).toFixed(4) + '%' }) : '<p class="hint">对方未提供股东名册字段。</p>'}
    <p class="hint">最近事件：${(s.recentEvents || []).map(e => esc(EVENT_CN[e.type] || e.type)).join('、')}</p>`;
  const cs = s.childrenSummary || [];
  if (cs.length) h += `<p class="hint">其下级公司（${cs.length} 家·逐层只读汇总，凭证各层自管、不出服务端）：</p>` + cs.map(c => groupCard(c, lvl + 1)).join('');
  return h + '</div>';
}
async function evOcr() {
  const f = $('ocrFile') && $('ocrFile').files[0];
  if (!f) { alert('请先选择票据/回单图片'); return; }
  const b64 = await new Promise(r => { const rd = new FileReader(); rd.onload = () => r(String(rd.result).split(',')[1]); rd.readAsDataURL(f); });
  try {
    const j = await api('/api/ocr/recognize', 'POST', { image: b64, name: f.name });
    $('modalTitle').textContent = 'OCR 识别结果（核对后再导入）';
    $('modalBody').innerHTML = `<p class="hint">识别文本仅供参考：核对并整理成 CSV 表头格式后再用「导入银行流水 CSV」；OCR 不自动入账。</p><textarea id="ocrText" style="width:100%;height:220px">${esc(j.text || '')}</textarea><div class="row"><button onclick="navigator.clipboard.writeText($('ocrText').value);this.textContent='已复制'">复制文本</button><button class="ghost" onclick="closeModal()">关闭</button></div>`;
    $('modal').style.display = 'flex';
  } catch (e) { alert(e.message); }
}
function evImportFlows() {
  const f = $('bankCsv'); if (!f || !f.files[0]) return alert('请先选择 CSV 文件');
  const rd = new FileReader();
  rd.onload = () => {
    const lines = String(rd.result).replace(/^\uFEFF/, '').split(/\r?\n/).filter(x => x.trim() !== '');
    if (!lines.length) return alert('文件为空');
    const rows = lines.map(evCsvSplit);
    const head = rows[0].map(x => x.toLowerCase());
    const ai = head.findIndex(x => ['金额', 'amount'].includes(x));
    if (ai < 0) return alert('未找到“金额”列，请确认表头：流水号,收/支,对方,金额,日期');
    const idx = (names, d) => { const i = head.findIndex(x => names.includes(x)); return i < 0 ? d : i; };
    const iId = idx(['流水号', 'flowid'], 0), iDir = idx(['收/支', '收支', 'direction'], 1),
      iCp = idx(['对方', '对方户名', 'counterparty'], 2), iDt = idx(['日期', '流水日期', 'flowdate'], 4),
      iRef = idx(['关联事件', 'refeventid'], -1);
    const box = document.querySelector('#evFields [data-arr="flows"] .arrrows');
    const cols = ARR_COLS.flows; let n = 0;
    rows.slice(1).forEach(r => {
      const amt = Number(String(r[ai] || '').replace(/[^0-9.\-]/g, ''));
      if (!r.length || isNaN(amt)) return;
      const dirRaw = (r[iDir] || '').toLowerCase();
      const dir = /收|in|credit|贷/.test(dirRaw) ? 'In' : 'Out';
      const row = { flowId: r[iId] || ('F' + (n + 1)), direction: dir, counterparty: r[iCp] || '', amount: amt, flowDate: r[iDt] || '', refEventId: iRef >= 0 ? (r[iRef] || null) : null };
      box.insertAdjacentHTML('beforeend', evArrRow('flows', row, cols)); n++;
    });
    alert(`已导入 ${n} 行流水（请核对后再提交，提交即入链且不可改）`);
  };
  rd.readAsText(f.files[0], 'utf-8');
}
function evObj(o, prefix) {
  let h = '';
  for (const [k, v] of Object.entries(o)) {
    const p = prefix ? prefix + '.' + k : k, label = cnKey(k);
    if (Array.isArray(v)) {
      if (v.length && typeof v[0] === 'object') {
        const cols = Object.entries(v[0]).map(([kk, vv]) => [kk, typeof vv === 'number' ? 'num' : typeof vv === 'boolean' ? 'bool' : 'str']);
        h += `<div class="card" data-arr="${p}"><h4>${label}（明细行，可增删）</h4><div class="arrrows">${v.map(r => evArrRow(p, r, cols)).join('')}</div><button class="ghost" onclick="evAddRow('${p}')">＋加一行</button>` + (p === 'flows' ? `<div class="row"><input type="file" id="bankCsv" accept=".csv,text/csv"><button class="ghost" onclick="evImportFlows()">导入银行流水 CSV</button><span class="hint">表头：流水号,收/支,对方,金额,日期[,关联事件]；收/支填 In/Out 或 收/支</span></div><div class="row"><input type="file" id="ocrFile" accept="image/*"><button class="ghost" onclick="evOcr()">OCR 识别票据</button><span class="hint">纸面回单/票据拍照识别为文本，核对整理后再导入；OCR 不自动入账（须配置 OCR 服务）</span></div>` : '') + `</div>`;
      } else if (ARR_COLS[k] && !v.length) {
        h += `<div class="card" data-arr="${p}"><h4>${label}（明细行，可增删）</h4><div class="arrrows"></div><button class="ghost" onclick="evAddRow('${p}')">＋加一行</button></div>`;
      } else {
        h += `<div class="row"><b style="min-width:110px">${label}</b><input data-p="${p}" data-t="list" value="${esc(v.join(','))}" placeholder="多个用逗号分隔" style="flex:1"></div>`;
      }
    } else if (v && typeof v === 'object') {
      h += Object.keys(v).length ? `<div class="card"><h4>${label}</h4>${evObj(v, p)}</div>` : `<input type="hidden" data-p="${p}" data-t="emptyobj" value="">`;
    } else if (typeof v === 'boolean') {
      h += `<div class="row"><b style="min-width:110px">${label}</b><select data-p="${p}" data-t="bool"><option value="true"${v ? ' selected' : ''}>是</option><option value="false"${!v ? ' selected' : ''}>否</option></select></div>`;
    } else {
      h += `<div class="row"><b style="min-width:110px">${label}</b><input data-p="${p}" data-t="${typeof v === 'number' ? 'num' : 'str'}" value="${esc(v == null ? '' : String(v))}" style="flex:1"></div>`;
    }
  }
  return h;
}
function evTemplate() { $('evFields').innerHTML = evObj(TEMPLATES[$('evType').value], ''); $('evOpRow').style.display = CRIT.has($('evType').value) ? 'flex' : 'none'; loadEvTemplates(); }
// 1.9.5 从决议带入批准参数：同名简单字段直接填值，明细行按决议重建；嵌套对象仍由操作员按中文表单填写
function evFillFromRes() {
  const no = ($('evRes').value || '').trim(); if (!no) return;
  const r = (window.RES_CACHE || []).find(x => x.resolution_no === no);
  if (!r) { $('evResult').className = 'msg err'; $('evResult').textContent = '未找到该决议（下拉只列已通过且未执行的决议；编号也可手输）'; return; }
  const params = r.params || {}; let n = 0;
  for (const [k, v] of Object.entries(params)) {
    if (v != null && typeof v === 'object' && !Array.isArray(v)) continue;
    const el = document.querySelector(`#evFields [data-p="${k}"]`);
    if (el && !Array.isArray(v)) { el.value = v == null ? '' : String(v); n++; continue; }
    const box = document.querySelector(`#evFields [data-arr="${k}"]`);
    if (box && Array.isArray(v)) {
      const cols = ARR_COLS[k] || (v[0] && typeof v[0] === 'object' ? Object.entries(v[0]).map(([kk, vv]) => [kk, typeof vv === 'number' ? 'num' : typeof vv === 'boolean' ? 'bool' : 'str']) : [['materialId', 'str'], ['qty', 'num']]);
      box.querySelector('.arrrows').innerHTML = v.map(row => evArrRow(k, row, cols)).join(''); n++;
    }
  }
  $('evResult').className = n ? 'msg ok' : 'msg err';
  $('evResult').textContent = n ? `已从决议 ${no} 带入 ${n} 项批准参数，请补齐其余字段后提交（提交时仍会与决议自动一致性比对）` : `决议 ${no} 的参数与当前事件表单无同名字段，请核对事件类型是否选对`;
}
function evCollect() {
  const out = {};
  document.querySelectorAll('#evFields [data-p]').forEach(el => {
    const p = el.dataset.p; let v = el.value;
    if (el.dataset.t === 'num') v = v === '' ? null : Number(v);
    else if (el.dataset.t === 'bool') v = v === 'true';
    else if (el.dataset.t === 'list') v = v.split(/[,，]/).map(s => s.trim()).filter(Boolean);
    else if (el.dataset.t === 'emptyobj') v = {};
    setPath(out, p, v);
  });
  document.querySelectorAll('#evFields [data-arr]').forEach(box => {
    const rows = [...box.querySelectorAll('.arrrow')].map(r => {
      const o = {}; r.querySelectorAll('[data-k]').forEach(el => { let v = el.value; if (el.dataset.t === 'num') v = v === '' ? null : Number(v); else if (el.dataset.t === 'bool') v = v === 'true'; else if (v === '') v = null; o[el.dataset.k] = v; }); return o;
    });
    setPath(out, box.dataset.arr, rows);
  });
  return out;
}
// 知识产权流转/争议/续费：按类别给出中文字段，无需任何代码
const IR_FIELDS = {
  Transfer: [['counterparty', '受让方'], ['amount', '转让金额', 'num'], ['date', '日期']],
  License: [['counterparty', '被许可方'], ['amount', '许可费', 'num'], ['scope', '许可范围'], ['validUntil', '许可有效期至']],
  Pledge: [['counterparty', '质权人'], ['amount', '担保金额', 'num'], ['date', '日期']],
  Dispute: [['counterparty', '争议对方'], ['description', '争议情况'], ['date', '日期']],
  Litigation: [['counterparty', '诉讼对方'], ['description', '案情与进展'], ['date', '日期']],
  Renewal: [['validUntil', '新有效期至'], ['amount', '续费金额', 'num'], ['date', '续费日期']],
  StatusChange: [['status', '新状态'], ['reason', '变更原因']],
  Other: [['description', '记录内容'], ['date', '日期']]
};
function irFields() {
  $('irFields').innerHTML = (IR_FIELDS[$('irKind').value] || IR_FIELDS.Other).map(([k, l, t]) => `<div class="row"><b style="min-width:110px">${l}</b><input id="ir-${k}" type="${t === 'num' ? 'number' : 'text'}" placeholder="${l}" style="flex:1"></div>`).join('');
}
function irCollect() {
  const d = {};
  (IR_FIELDS[$('irKind').value] || IR_FIELDS.Other).forEach(([k, , t]) => { const el = $('ir-' + k); if (el && el.value !== '') d[k] = t === 'num' ? Number(el.value) : el.value; });
  return d;
}
// 设立向导高级章程条款编辑已随向导隔离至 wizard.js（设立后不下发）
// 扫码业务包：按贴码类型给出中文字段
const PK_FIELDS = {
  ProductionPack: [['orderNo', '工单号'], ['completedQty', '完成数量', 'num'], ['warehouse', '仓库'], ['employeeId', '员工编号'], ['process', '工序']],
  WarehouseIn: [['materialId', '物料编号'], ['warehouse', '仓库'], ['qty', '数量', 'num'], ['unitCost', '单位成本', 'num'], ['supplier', '供应商'], ['memo', '备注']],
  WarehouseOut: [['materialId', '物料编号'], ['warehouse', '仓库'], ['qty', '数量', 'num'], ['purpose', '用途']],
  WarehouseCount: [['materialId', '物料编号'], ['warehouse', '仓库'], ['countedQty', '实盘数量', 'num'], ['reason', '原因']],
  QualityCheck: [['batch', '批次'], ['product', '产品'], ['inspector', '检验人'], ['standard', '执行标准'], ['result', '结果', 'sel', { Pass: '合格', Fail: '不合格' }], ['qty', '数量', 'num'], ['orderNo', '工单号'], ['warehouse', '仓库'], ['employeeId', '员工编号'], ['process', '工序']],
  Logistics: [['tracking', '运单号'], ['stage', '环节', 'sel', { Ship: '发货', Transit: '在途', Arrive: '到达', Sign: '签收' }], ['batch', '批次']],
  Sales: [['orderId', '订单号'], ['customer', '客户'], ['amount', '金额', 'num'], ['materialId', '物料编号'], ['warehouse', '仓库'], ['qty', '数量', 'num'], ['employeeId', '员工编号']]
};
function pkFields() {
  const f = PK_FIELDS[$('pkKind').value] || [];
  $('pkFields').innerHTML = f.map(([k, l, t, opts]) => `<div class="row"><b style="min-width:110px">${l}</b>` + (t === 'sel'
    ? `<select id="pk-${k}">${Object.entries(opts).map(([a, b]) => `<option value="${a}">${b}</option>`).join('')}</select>`
    : `<input id="pk-${k}" type="${t === 'num' ? 'number' : 'text'}" placeholder="${l}" style="flex:1">`) + `</div>`).join('');
}
function pkCollect() {
  const d = {};
  (PK_FIELDS[$('pkKind').value] || []).forEach(([k, , t]) => { const el = $('pk-' + k); if (el && el.value !== '') d[k] = t === 'num' ? Number(el.value) : el.value; });
  return d;
}

// ---------- 经营业务通用台账（37 菜单：新增领域页面 + 现有菜单补充面板） ----------
const BIZ_FIELDS = {
  customer: [['category', '客户分类'], ['credit', '信用额度', 'number'], ['contact', '联系人及方式']],
  sales_quote: [['customer', '客户'], ['product', '产品'], ['price', '报价', 'number'], ['valid', '有效期']],
  sales_order: [['customer', '客户'], ['contract', '关联合同号'], ['product', '产品'], ['qty', '数量', 'number'], ['price', '单价', 'number'], ['outbound', '出库单号'], ['invoice', '发票号'], ['ar', '应收单号']],
  sales_return: [['order', '原订单号'], ['qty', '退货数量', 'number'], ['reason', '退货原因']],
  sales_receipt: [['customer', '客户'], ['ar', '应收单号'], ['bank', '收款账户']],
  warehouse: [['location', '库位'], ['keeper', '保管人']],
  material: [['unit', '单位'], ['spec', '规格'], ['batch', '批次规则'], ['serial', '序列号规则']],
  stock_move: [['type', '类型(入库/出库/调拨/冻结/解冻/报废)'], ['material', '物料'], ['warehouse', '仓库'], ['qty', '数量', 'number'], ['batch', '批次'], ['cost', '成本', 'number']],
  stock_count: [['warehouse', '仓库'], ['material', '物料'], ['book', '账面数', 'number'], ['counted', '实盘数', 'number']],
  stock_alert: [['material', '物料'], ['level', '预警线', 'number'], ['reason', '预警/冻结/损耗原因']],
  bom: [['product', '产品'], ['components', '组件及用量'], ['route', '工艺路线/工序']],
  prod_plan: [['product', '产品'], ['qty', '计划数量', 'number'], ['start', '计划开始'], ['end', '计划结束']],
  prod_order: [['plan', '关联计划'], ['product', '产品'], ['qty', '数量', 'number'], ['process', '工序'], ['assignee', '任务分配'], ['progress', '进度%'], ['report', '报工/计件产量'], ['rework', '返工/报废'], ['cost', '生产成本', 'number']],
  supplier: [['category', '分类'], ['qualification', '资质'], ['admit', '准入状态']],
  supplier_quote: [['supplier', '供应商'], ['material', '物料'], ['price', '报价', 'number'], ['compare', '比价结论']],
  supplier_eval: [['supplier', '供应商'], ['delivery', '交付跟踪'], ['quality', '质量评价'], ['risk', '供应风险']],
  supplier_recon: [['supplier', '供应商'], ['ap', '应付单号'], ['diff', '对账差异', 'number']],
  qc_standard: [['item', '检验项目'], ['index', '指标'], ['stage', '阶段(原料/过程/成品)']],
  qc_record: [['stage', '阶段(原料/过程/成品)'], ['batch', '批次'], ['standard', '质检标准'], ['result', '结果(合格/不合格)'], ['inspector', '检验人']],
  qc_nonconform: [['batch', '批次'], ['type', '类型(返工/复检/投诉/整改)'], ['action', '处理措施'], ['trace', '追溯记录']],
  asset_card: [['category', '类别(设备/房产/车辆/办公)'], ['location', '地点'], ['keeper', '责任人'], ['value', '原值', 'number']],
  asset_flow: [['asset', '资产编号'], ['type', '类型(领用/归还/调拨/盘点/维修/保养/报废/处置)'], ['detail', '说明']],
  hr_record: [['employee', '员工'], ['type', '类型(入职/离职/调岗/晋升/编制)'], ['dept', '部门/岗位'], ['detail', '说明']],
  attendance: [['employee', '员工'], ['period', '期间'], ['overtime', '加班时数', 'number'], ['leave', '休假天数', 'number']],
  training: [['employee', '员工'], ['course', '培训/考核'], ['score', '成绩']],
  tax_subject: [['identity', '纳税人身份'], ['taxes', '税种'], ['region', '地区电子税务局入口']],
  tax_invoice: [['type', '进项/销项'], ['no', '发票号'], ['tax', '税额', 'number']],
  tax_filing: [['period', '所属期'], ['tax', '税种'], ['status', '申报状态'], ['receipt', '税务机关回执'], ['paid', '完税凭证号']],
  tax_risk: [['risk', '风险描述'], ['level', '等级']],
  budget: [['scope', '范围(年度/部门/项目/采购/销售/生产/资金/人力)'], ['period', '期间'], ['amount', '预算额', 'number']],
  budget_exec: [['budget', '预算编号'], ['actual', '实际额', 'number'], ['type', '类型(执行/差异/调整/超预算预警)']],
  project: [['owner', '负责人'], ['members', '成员'], ['plan', '计划'], ['budget', '预算', 'number'], ['contract', '合同号'], ['accept', '验收状态']],
  project_task: [['project', '项目编号'], ['task', '任务'], ['progress', '进度%'], ['cost', '成本', 'number'], ['pay', '收付款单号']],
  carrier: [['name', '物流商'], ['route', '路线'], ['contact', '联系方式']],
  transport_order: [['carrier', '物流商'], ['waybill', '运单号'], ['from', '发货地'], ['to', '收货地'], ['fee', '运费', 'number'], ['status', '状态(在途/签收/异常/逆向)']],
  crm_follow: [['customer', '客户'], ['need', '需求'], ['quote', '报价历史'], ['next', '下次跟进']],
  crm_complaint: [['customer', '客户'], ['issue', '投诉/售后问题'], ['satisfaction', '满意度']],
  service_ticket: [['customer', '客户'], ['product', '产品/保修档案'], ['fault', '故障描述'], ['assignee', '服务人员'], ['type', '类型(维修/退换货/投诉)'], ['fee', '服务费用', 'number']],
  bank_account: [['bank', '银行'], ['no', '账号'], ['balance', '余额', 'number']],
  fund_flow: [['type', '类型(收款/付款/内部调拨/银行对账)'], ['account', '账户'], ['amount', '金额', 'number'], ['counter', '对方']],
  fund_plan: [['period', '期间'], ['inflow', '预计流入', 'number'], ['outflow', '预计流出', 'number'], ['loan', '融资/还款计划'], ['risk', '资金风险']],
  org_unit: [['type', '类型(法人/分公司/子公司/部门/岗位)'], ['parent', '上级'], ['head', '负责人']],
  org_role: [['role', '角色'], ['scope', '数据访问范围'], ['grant', '审批授权']],
  org_security: [['type', '类型(MFA/会话/登录记录/异常登录/权限变更)'], ['account', '账号'], ['detail', '说明']],
  sys_backup: [['type', '类型(备份/完整性验证/恢复/异地备份)'], ['target', '对象'], ['result', '结果']],
  sys_key: [['key', '密钥标识'], ['action', '管理/轮换'], ['detail', '说明']],
  sys_data: [['type', '类型(导入/导出/迁移/保留策略/归档)'], ['scope', '范围'], ['detail', '说明']],
  sys_log: [['type', '类型(运行日志/安全事件/灾备演练/完整性检查)'], ['detail', '记录']],
  report_snapshot: [['scope', '范围(总报表/收入利润/成本/现金流/采购/销售/库存/生产/质量/人力/资产/税务/部门/项目/合并/自定义)'], ['period', '期间'], ['figure', '关键数值', 'number']],
  admin_item: [['type', '类型(办公用品/行政采购/车辆/场地/印章证照/资质证书)'], ['detail', '说明'], ['expire', '证照到期日']],
  admin_meeting: [['type', '类型(会议/纪要/出差/差旅)'], ['date', '日期'], ['detail', '内容']],
  admin_approval: [['item', '行政事项'], ['result', '审批结果']],
  todo_meta: [['todo', '待办编号'], ['priority', '优先级'], ['due', '截止时间'], ['owner', '责任人']],
  todo_transfer: [['todo', '待办编号'], ['from', '转交自'], ['to', '转交至'], ['reason', '处理/超期说明']],
  equity_pledge: [['shareholder', '股东'], ['type', '类型(质押/冻结/限制)'], ['qty', '涉及股数', 'number'], ['detail', '说明']],
  equity_relation: [['subject', '主体'], ['relation', '实际控制人/最终受益人/多层级关系']],
  equity_right: [['shareholder', '股东'], ['scope', '查阅范围'], ['at', '查阅时间']],
  res_progress: [['res', '决议编号'], ['progress', '执行进度%'], ['valid', '有效期'], ['done', '完成情况']],
  res_version: [['res', '决议编号'], ['type', '类型(变更/撤销)'], ['version', '历史版本']],
  submit_draft: [['type', '类型(草稿/审核/退回/历史导入)'], ['ref', '关联单据'], ['detail', '说明']],
  rule_meta: [['rule', '规则编号'], ['source', '来源'], ['maker', '制定人'], ['reviewer', '审核人'], ['effective', '生效/失效日期'], ['scope', '适用范围']],
  div_payment: [['div', '分红方案'], ['shareholder', '股东'], ['paid', '支付状态'], ['voucher', '凭证号']],
  audit_report: [['scope', '审计范围'], ['level', '风险等级'], ['result', '结论'], ['repair', '受控修复记录']],
  attendance_pay: [['employee', '员工'], ['period', '期间'], ['overtime', '加班', 'number'], ['piece', '工序计件单价'], ['deduct', '质量扣奖', 'number']],
  expense_claim: [['employee', '报销人'], ['type', '费用类型'], ['amount', '金额', 'number'], ['voucher', '凭证']],
  fund_transfer_fin: [['type', '类型(资金收支/内部调拨)'], ['amount', '金额', 'number'], ['account', '账户']],
  fin_period: [['period', '会计期间'], ['type', '类型(结账/反结账/调整凭证/多法人合并)'], ['voucher', '凭证号']],
  purchase_req: [['type', '类型(申请/计划/询价/比价/审批)'], ['material', '物料'], ['qty', '数量', 'number'], ['supplier', '供应商']],
  purchase_return: [['order', '采购单号'], ['type', '类型(退货/发票/付款/交付评价/异常)'], ['detail', '说明']],
  notify_template: [['channel', '渠道'], ['template', '模板内容'], ['filter', '敏感字段过滤'], ['subscribe', '订阅规则']],
  notify_retry: [['log', '发送记录'], ['status', '送达状态'], ['retry', '重试次数', 'number']],
  investigation: [['complaint', '举报编号'], ['stage', '阶段(分配/取证/说明/回避/结论/整改复查)'], ['detail', '记录']],
  ip_renewal: [['ip', '产权编号'], ['fee', '年费/续费', 'number'], ['due', '到期日']],
  ip_license: [['ip', '产权编号'], ['type', '类型(许可/授权/转让/质押/争议/侵权)'], ['counter', '对方'], ['detail', '说明']],
  esop_intent: [['employee', '员工'], ['type', '类型(意愿/资格/认购/缴款)'], ['amount', '金额', 'number']],
  esop_vest: [['employee', '员工'], ['type', '类型(期权归属/虚拟股权/离职退出/回购转让)'], ['qty', '股数', 'number']],
  scan_offline: [['device', '设备'], ['count', '缓存条数', 'number'], ['status', '补传状态']],
  scan_label: [['type', '类型(产品/物料/工单/工序/批次)'], ['ref', '关联编号'], ['barcode', '条码']],
  contract_milestone: [['contract', '合同编号'], ['type', '类型(履约/收付款/发票/交付/变更/续签/解除/到期/违约争议)'], ['progress', '进度%'], ['detail', '说明']],
  legal_case: [['type', '类型(诉讼/仲裁/行政处罚/劳动争议/合同纠纷/知识产权纠纷)'], ['caseNo', '案号'], ['stage', '阶段'], ['detail', '进展']],
  legal_opinion: [['type', '类型(意见书/函件/律师顾问)'], ['lawyer', '律师/顾问'], ['detail', '内容']],
  module_meta: [['module', '模块'], ['type', '类型(依赖/初始化/迁移/版本/权限/保留策略/升级兼容)'], ['detail', '说明']],
};
const BIZ_STATUS = ['待处理', '进行中', '待审批', '已完成', '已关闭'];
const MENU_BIZ = {
  sales: ['customer', 'sales_quote', 'sales_order', 'sales_return', 'sales_receipt'],
  stock: ['warehouse', 'material', 'stock_move', 'stock_count', 'stock_alert'],
  prod: ['bom', 'prod_plan', 'prod_order'],
  supply: ['supplier', 'supplier_quote', 'supplier_eval', 'supplier_recon'],
  quality: ['qc_standard', 'qc_record', 'qc_nonconform'],
  asset: ['asset_card', 'asset_flow'],
  hr: ['hr_record', 'attendance', 'training'],
  tax: ['tax_subject', 'tax_invoice', 'tax_filing', 'tax_risk'],
  budget: ['budget', 'budget_exec'],
  project: ['project', 'project_task'],
  logistics: ['carrier', 'transport_order'],
  crm: ['crm_follow', 'crm_complaint'],
  aftersale: ['service_ticket'],
  fund: ['bank_account', 'fund_flow', 'fund_plan'],
  org: ['org_unit', 'org_role', 'org_security'],
  syssec: ['sys_backup', 'sys_key', 'sys_data', 'sys_log'],
  analytics: ['report_snapshot'],
  admin: ['admin_item', 'admin_meeting', 'admin_approval'],
};
const BIZ_EXTRA = {
  todo: ['todo_meta', 'todo_transfer'], cap: ['equity_pledge', 'equity_relation', 'equity_right'],
  res: ['res_progress', 'res_version'], submit: ['submit_draft'], rules: ['rule_meta'], div: ['div_payment'],
  audit: ['audit_report'], pay: ['attendance_pay'], fin: ['expense_claim', 'fund_transfer_fin', 'fin_period'],
  scm: ['purchase_req', 'purchase_return'], groups: ['notify_template', 'notify_retry'], report: ['investigation'],
  ip: ['ip_renewal', 'ip_license'], esop: ['esop_intent', 'esop_vest'], scan: ['scan_offline', 'scan_label'],
  contract: ['contract_milestone'], legal: ['legal_case', 'legal_opinion'], module: ['module_meta'],
};
const BIZ_CN = { customer: '客户档案', sales_quote: '销售报价', sales_order: '销售订单', sales_return: '销售退货', sales_receipt: '销售收款', warehouse: '仓库库位', material: '物料商品档案', stock_move: '出入库/调拨/冻结/报废', stock_count: '库存盘点', stock_alert: '库存预警', bom: 'BOM/工艺路线', prod_plan: '生产计划', prod_order: '生产订单/工单/报工', supplier: '供应商档案/准入', supplier_quote: '供应商报价/比价', supplier_eval: '供应商评价/交付/风险', supplier_recon: '供应商对账/应付', qc_standard: '质检标准/项目', qc_record: '检验记录', qc_nonconform: '不合格品/整改/追溯', asset_card: '资产档案', asset_flow: '资产领用/调拨/盘点/维修/处置', hr_record: '人事变动/编制', attendance: '考勤休假', training: '培训考核', tax_subject: '纳税主体/税种', tax_invoice: '发票/进销项', tax_filing: '申报/回执/完税', tax_risk: '税务风险', budget: '预算编制/审批', budget_exec: '预算执行/差异/调整', project: '项目档案/立项/验收', project_task: '项目任务/成本/收付款', carrier: '物流商档案', transport_order: '运输订单/运单/签收', crm_follow: '客户跟进/需求', crm_complaint: '客户投诉/满意度', service_ticket: '售后工单/保修/维修', bank_account: '银行账户', fund_flow: '资金收付/调拨/对账', fund_plan: '资金计划/现金流预测/融资', org_unit: '组织/法人/部门/岗位', org_role: '角色权限/数据范围', org_security: '登录安全/会话/权限审计', sys_backup: '备份/验证/恢复/异地', sys_key: '密钥管理/轮换', sys_data: '导入导出/迁移/归档', sys_log: '运行日志/安全事件/演练', report_snapshot: '经营报表/分析/导出', admin_item: '办公用品/车辆/印章证照', admin_meeting: '会议/出差差旅', admin_approval: '行政事项审批', todo_meta: '优先级/截止/责任人', todo_transfer: '处理/转交/超期记录', equity_pledge: '质押/冻结/限制', equity_relation: '实控人/受益人/多层级', equity_right: '知情权查阅记录', res_progress: '执行进度/有效期', res_version: '变更/撤销/历史版本', submit_draft: '草稿/审核/退回/导入', rule_meta: '规则来源/版本/适用范围', div_payment: '分红支付/凭证', audit_report: '审计报告/风险/历史', attendance_pay: '考勤/计件单价/扣奖', expense_claim: '费用报销', fund_transfer_fin: '资金收支/调拨', fin_period: '结账/反结账/调整/合并', purchase_req: '采购申请/计划/询价/审批', purchase_return: '退货/发票/付款/评价', notify_template: '通知模板/订阅/过滤', notify_retry: '失败重试/送达状态', investigation: '调查取证/回避/结论/整改', ip_renewal: '续费/年费提醒', ip_license: '许可/转让/质押/争议', esop_intent: '入股意愿/资格/缴款', esop_vest: '归属/虚拟股/退出回购', scan_offline: '离线缓存/断网补传', scan_label: '条码/标识生成', contract_milestone: '履约/收付款/变更/到期/违约', legal_case: '诉讼/仲裁/处罚/纠纷', legal_opinion: '意见书/函件/顾问', module_meta: '依赖/迁移/版本/保留策略' };
async function bizRows(kind) { const j = await api('/api/biz?kind=' + encodeURIComponent(kind)); return j.rows || []; }
function humanData(kind, data) {
  const labels = {}; (BIZ_FIELDS[kind] || []).forEach(x => { labels[x[0]] = x[1]; });
  return Object.entries(data).filter(([, v]) => v !== '' && v != null).map(([k, v]) => (labels[k] || cnKey(k)) + '：' + v).join('；');
}
function bizForm(kind) {
  const f = BIZ_FIELDS[kind] || [];
  return `<details class="panel"><summary>登记${BIZ_CN[kind] || kind}</summary><form id="bf-${kind}" onsubmit="bizSubmit(event,'${kind}')">
    <p><input name="title" placeholder="标题/摘要" required style="width:100%"></p>
    <p class="row"><input name="refId" placeholder="关联编号(订单/员工/合同等)" style="flex:1"><input name="owner" placeholder="责任人" style="flex:1"><select name="priority"><option>高</option><option selected>中</option><option>低</option></select><input name="dueAt" type="date" title="截止时间"><input name="amount" type="number" step="0.01" placeholder="金额" style="width:110px"></p>
    ${f.map(x => `<p><input name="data.${x[0]}" type="${x[2] || 'text'}" placeholder="${x[1]}" style="width:100%"></p>`).join('')}
    <p class="row"><input name="links" placeholder="关联引用,逗号分隔(如 PO-1,EMP-1)" style="flex:1"><input name="note" placeholder="备注/凭证说明" style="flex:1"></p>
    <p><button type="submit">提交入账（事件链留痕）</button></p></form></details>`;
}
async function bizSection(kinds, heading) {
  let h = heading ? `<h3>${heading}</h3>` : '';
  for (const k of kinds) {
    const rows = await bizRows(k);
    h += `<div class="panel"><h4>${BIZ_CN[k] || k} <span class="hint">${rows.length} 条</span></h4>`;
    h += rows.length ? `<table><thead><tr><th>标题</th><th>关联</th><th>责任人</th><th>优先级</th><th>截止</th><th>金额</th><th>状态</th><th>操作</th></tr></thead><tbody>` + rows.map(r => `<tr>
      <td>${esc(r.title)}${r.data && Object.keys(r.data).length ? `<br><span class="hint">${esc(humanData(k, r.data))}</span>` : ''}<br><span class="hint">${esc(r.record_id)} · ${esc((r.at || '').slice(0, 10))}</span></td>
      <td>${esc(r.ref_id || '')} ${(r.links || []).map(l => `<code class="hint">${esc(l)}</code>`).join(' ')}</td>
      <td>${esc(r.owner)}</td><td>${esc(r.priority)}</td><td>${esc((r.due_at || '').slice(0, 10))}</td><td>${money(r.amount)}</td>
      <td><span class="tag ${r.status === '已完成' ? 'ok' : r.status === '已关闭' ? 'dim' : 'warn'}">${esc(r.status)}</span></td>
      <td><select onchange="bizStatus('${esc(r.record_id)}',this.value)">${BIZ_STATUS.map(s => `<option ${s === r.status ? 'selected' : ''}>${s}</option>`).join('')}</select></td></tr>`).join('') + '</tbody></table>' : '<p class="hint">暂无记录。</p>';
    h += bizForm(k) + '</div>';
  }
  return h;
}
async function bizSubmit(ev, kind) {
  ev.preventDefault();
  const fd = new FormData(ev.target); const data = {};
  const payload = { kind };
  for (const [k, v] of fd.entries()) {
    if (k.startsWith('data.')) data[k.slice(5)] = v; else payload[k] = v;
  }
  payload.data = data;
  payload.links = (payload.links || '').split(',').map(s => s.trim()).filter(Boolean);
  payload.amount = parseFloat(payload.amount || '0') || 0;
  try { await api('/api/biz', 'POST', payload); ev.target.reset(); openTab(curTab); }
  catch (e) { alert(e.message); }
}
async function bizStatus(recordId, status) {
  try { await api('/api/biz-status', 'POST', { recordId, status, note: '' }); openTab(curTab); } catch (e) { alert(e.message); }
}
// 1.9.6 集团树：登记下级 / 签发凭证 / 吊销 / 移除
async function groupAddInternal() {
  try { await api('/api/group/internal-parties', 'POST', { name: $('ipName').value, note: $('ipNote').value }); openTab('group'); } catch (e) { alert(e.message); }
}
async function groupDelInternal(id) {
  if (!confirm('移除该内部往来对象？候选提取将不再包含它')) return;
  try { await api('/api/group/internal-parties/delete', 'POST', { id }); openTab('group'); } catch (e) { alert(e.message); }
}
async function consAdd() {
  try { await api('/api/group/eliminations', 'POST', { kind: $('ceKind').value, amount: parseFloat($('ceAmount').value || '0'), note: $('ceNote').value }); openTab('group'); } catch (e) { alert(e.message); }
}
async function consAuto(kind, amount) {
  if (!confirm('按候选合计 ' + amount + ' 登记抵消分录？登记前请核对内部交易凭据')) return;
  try { await api('/api/group/eliminations', 'POST', { kind, amount, note: '按内部往来候选一键登记' }); openTab('group'); } catch (e) { alert(e.message); }
}
async function consDel(id) {
  if (!confirm('删除该抵消分录？合并数将回加')) return;
  try { await api('/api/group/eliminations/delete', 'POST', { id }); openTab('group'); } catch (e) { alert(e.message); }
}
async function groupAddChild() {
  let headers = {}, map = {};
  try { headers = $('gcHeaders').value.trim() ? JSON.parse($('gcHeaders').value) : {}; } catch { return alert('请求头不是合法 JSON'); }
  try { map = $('gcMap').value.trim() ? JSON.parse($('gcMap').value) : {}; } catch { return alert('字段映射不是合法 JSON'); }
  try {
    await api('/api/group/children', 'POST', { name: $('gcName').value, kind: $('gcKind').value, baseUrl: $('gcUrl').value, token: $('gcTok').value, method: $('gcMethod').value, headers, body: $('gcBody').value, map });
    alert('登记成功，接口校验通过'); openTab('group');
  } catch (e) { alert(e.message); }
}
async function groupRemoveChild(id) {
  if (!confirm('移除该下级登记？（不影响下级实例本身）')) return;
  try { await api('/api/group/children/remove', 'POST', { id }); openTab('group'); } catch (e) { alert(e.message); }
}
async function groupGrant() {
  try {
    const j = await api('/api/group/grant', 'POST', { parentName: $('ggParent').value, days: parseInt($('ggDays').value || '0', 10) || 0 });
    $('ggMsg').className = 'msg ok'; $('ggMsg').textContent = '凭证（仅显示这一次，请立即复制交上级操作员）：' + j.token;
  } catch (e) { $('ggMsg').className = 'msg err'; $('ggMsg').textContent = e.message; }
}
async function groupRevoke(id) {
  if (!confirm('吊销后上级立即无法读取本公司，确认？')) return;
  try { await api('/api/group/revoke', 'POST', { id }); openTab('group'); } catch (e) { alert(e.message); }
}
// ---------- 2.3.1–2.3.4：发票中心页签＋各域补充面板 ----------
async function gotoSubmit(t, preset) {
  if (ME.role !== 'Operator') { alert('仅操作员可录入；治理身份请在决议页表决。'); return; }
  await openTab('submit');
  $('evType').value = t; evTemplate();
  const set = (p, val) => {
    let el = document.querySelector(`[data-p="${p}"]`);
    if (!el) { el = document.createElement('input'); el.type = 'hidden'; el.dataset.p = p; el.dataset.t = typeof val === 'number' ? 'num' : 'str'; $('evFields').appendChild(el); }
    if (el.tagName === 'SELECT') el.value = String(val); else el.value = val == null ? '' : String(val);
  };
  for (const [k, v] of Object.entries(preset || {})) {
    if (v && typeof v === 'object' && !Array.isArray(v)) { for (const [sk, sv] of Object.entries(v)) set(k + '.' + sk, sv); }
    else set(k, v);
  }
}
async function invVerify(id) {
  const r = await api('/api/invoice/verify?invoiceId=' + encodeURIComponent(id));
  if (!r.configured) { alert(r.guide); await gotoSubmit('InvoiceVerified', { invoiceId: id }); return; }
  alert('服务商查验结论：' + r.status + '（参考 ' + r.reference + '）');
  await gotoSubmit('InvoiceVerified', { invoiceId: id, verifyStatus: r.status === 'Verified' ? 'Verified' : 'Failed', reference: r.reference });
}
async function invIssue() {
  try {
    const r = await api('/api/invoice/issue', 'POST', {});
    if (!r.configured) { alert(r.guide); await gotoSubmit('InvoiceRegistered'); return; }
    if (!r.invoiceNo) { alert('服务商未返回发票号码，请在服务商平台确认后手工登记。'); return; }
    alert('服务商已分配发票号码：' + r.invoiceNo + '，请补全其余信息后提交登记入链。');
    await gotoSubmit('InvoiceRegistered', { invoiceNo: r.invoiceNo, direction: 'Output' });
  } catch (e) { alert(e.message); }
}
RENDER.inv = async () => {
  const dir = ($('invDir') && $('invDir').value) || '';
  const pe = ($('invPeriod') && $('invPeriod').value) || '';
  const d = await api('/api/invoices?direction=' + encodeURIComponent(dir) + '&period=' + encodeURIComponent(pe));
  const isOp = ME.role === 'Operator';
  const stCn = { Issued: '已开具', Received: '已接收', Confirmed: '已确认用途', RedFlushed: '已红冲', TransferredOut: '已转出', Voided: '已作废' };
  const mtCn = { Matched: '四流一致', Partial: '部分一致', Unmatched: '不一致', Unchecked: '未勾稽' };
  let h = `<h2>发票中心（登记·验真·用途确认·红冲·四流勾稽）</h2>
  <div class="row"><select id="invDir"><option value="">全部方向</option><option value="Output"${dir === 'Output' ? ' selected' : ''}>销项</option><option value="Input"${dir === 'Input' ? ' selected' : ''}>进项</option></select>
  <input id="invPeriod" value="${esc(pe)}" placeholder="YYYY-MM" style="width:110px"><button onclick="openTab('inv')">查询</button>
  ${isOp ? '<button class="blue" onclick="gotoSubmit(\'InvoiceRegistered\')">登记发票</button><button class="ghost" onclick="invIssue()">服务商开票</button>' : ''}</div>
  <p>销项税额合计 <b>${money(d.outputTax)}</b> · 已确认用途进项税额 <b>${money(d.confirmedInputTax)}</b> · 待对方确认红字单 <b>${d.waitingConfirm}</b> 张</p>
  <p class="hint">流程：登记（号码＋原件哈希）→ 验真（配置服务商自动四要素查验，未配置则手工查验后录入结论）→ 进项用途确认（进入留抵池）→ 红冲（已抵扣/已入账须72小时内对方确认）。四流勾稽=订单/合同/资金/物流引用比对，不一致自动生成税务风险待办。本系统不代替税务机关开票。</p>
  ${table([['invoice_no', '发票号码'], ['direction', '方向'], ['counterparty', '对方'], ['amount', '不含税'], ['tax_rate', '税率'], ['tax_amount', '税额'], ['total', '价税合计'], ['issued_on', '开票日'], ['period', '所属期'], ['status', '状态'], ['verify_status', '验真'], ['match_status', '勾稽']],
    d.rows.map(r => Object.assign({}, r, { direction: r.direction === 'Output' ? '销项' : '进项', status: stCn[r.status] || r.status, match_status: mtCn[r.match_status] || r.match_status })),
    { amount: money, tax_amount: money, total: money })}
  <h3>逐张操作</h3>
  ${d.rows.map(r => `<div class="row"><b style="min-width:150px">${esc(r.invoice_no || r.invoice_id)}</b>
    ${isOp ? `<button class="ghost" onclick="invVerify('${esc(r.invoice_id)}')">验真</button>` : ''}
    ${isOp && r.direction === 'Input' && !r.use_confirmed && r.status !== 'RedFlushed' ? `<button class="ghost" onclick="gotoSubmit('InvoiceUsageConfirmed',{invoiceId:'${esc(r.invoice_id)}'})">用途确认</button>` : ''}
    ${isOp && r.status !== 'RedFlushed' && !r.red_of ? `<button class="warn" onclick="gotoSubmit('InvoiceRedFlushed',{blueId:'${esc(r.invoice_id)}'})">红冲</button>` : ''}
    ${isOp && r.confirm_status === 'WaitingConfirm' ? `<button class="ghost" onclick="gotoSubmit('InvoiceRedConfirmed',{blueId:'${esc(r.red_of)}'})">录入确认单</button>` : ''}
    <span class="hint">${esc(r.counterparty)} · ${stCn[r.status] || r.status}${r.confirm_status === 'WaitingConfirm' ? ' · 待确认（72小时）' : ''}</span></div>`).join('') || '<p class="hint">暂无发票</p>'}`;
  $('tabBody').innerHTML = h;
};
async function capExtra() {
  const [calls, dil, em] = await Promise.all([api('/api/capital-calls'), api('/api/dilution'), api('/api/equity-mode')]);
  const isOp = ME.role === 'Operator';
  window.EQ_ABS = window.EQ_ABS || {};
  return `<h3>股东催缴与失权（公司法第52条：宽限≥60日）</h3>
  ${isOp ? '<div class="row"><button class="blue" onclick="gotoSubmit(\'CapitalCallIssued\')">发出催缴书（需决议）</button></div>' : ''}
  ${table([['call_id', '催缴书'], ['party_id', '股东'], ['amount', '催缴额'], ['called_on', '发出日'], ['grace_deadline', '宽限至'], ['graceLeft', '剩余天数'], ['status', '状态']], calls, { amount: money })}
  ${isOp ? calls.filter(c => c.status === 'Called').map(c => `<div class="row"><b>${esc(c.call_id)}</b><button class="warn" onclick="gotoSubmit('CapitalCallForfeited',{callId:'${esc(c.call_id)}'})">宽限届满·失权决议执行</button><span class="hint">须先经股东会专项决议；失权后6个月内转让或减资注销，20个工作日内公示</span></div>`).join('') : ''}
  <h3>增资稀释影响台账</h3>
  ${table([['name', '股东'], ['before_ratio', '稀释前比例'], ['after_ratio', '稀释后比例'], ['subscribed', '认缴额'], ['paid_in', '实缴额']], dil)}
  <h3>股权计量模式（章程决议规定：百分比 / 绝对值）</h3>
  <p>当前模式：<b>${em.mode === 'Absolute' ? '绝对值（按决议金额分红）' : '百分比（按实缴比例分红）'}</b></p>
  ${em.mode === 'Absolute' ? table([['k', '股东'], ['v', '决议金额']], Object.entries(em.absolute || {}).map(([k, v]) => ({ k, v })), { v: money }) : ''}
  ${isOp ? `<div class="row"><input id="eqAbsParty" placeholder="股东ID" style="width:120px"><input id="eqAbsAmt" placeholder="分红金额" style="width:120px"><button class="ghost" onclick="eqAbsAdd()">加入金额表</button><button class="blue" onclick="gotoSubmit('EquityModeSet',{mode:'Absolute',absolute:window.EQ_ABS})">提交绝对值模式（需章程修正决议）</button><button class="ghost" onclick="gotoSubmit('EquityModeSet',{mode:'Percent'})">切回百分比模式</button></div><div id="eqAbsList" class="hint"></div>` : ''}`;
}
function eqAbsAdd() {
  const p = $('eqAbsParty').value.trim(), a = parseFloat($('eqAbsAmt').value);
  if (!p || isNaN(a) || a < 0) { alert('股东ID与金额必填'); return; }
  window.EQ_ABS[p] = a;
  $('eqAbsList').innerHTML = Object.entries(window.EQ_ABS).map(([k, v]) => `${esc(k)}：${money(v)}`).join('　');
}
async function hrExtra() {
  return `<h3>人力政策测算（延迟退休·最低缴费年限·社保基数上下限）</h3>
  <div class="row"><input id="hrBirth" placeholder="出生 YYYY-MM-DD" style="width:140px">
  <select id="hrGender"><option value="Male">男职工</option><option value="Female">女职工</option></select>
  <select id="hrCadre"><option value="0">女工人(原50)</option><option value="1">女干部(原55)</option></select>
  <input id="hrYear" placeholder="退休年份(默认今年)" style="width:140px">
  <button onclick="calcHr()">测算退休与缴费年限</button></div>
  <div class="row"><input id="hrBase" placeholder="申报社保基数" style="width:120px"><input id="hrMin" placeholder="当地下限(社平60%)" style="width:140px"><input id="hrMax" placeholder="当地上限(社平300%)" style="width:140px"><button class="ghost" onclick="calcHrBase()">基数校验</button></div>
  <div id="hrPolicyOut"></div>
  <p class="hint">依据：全国人大常委会渐进式延迟退休决定（2025-01-01 施行）；养老保险最低缴费年限 2030 年起每年提高6个月至20年；基数口径国办发〔2019〕13号（60%–300%）。测算仅供核定参考，申报以社保经办机构为准。</p>`;
}
async function calcHr() {
  const b = $('hrBirth').value; if (!b) { alert('出生日期必填'); return; }
  const r = await api(`/api/hr-policy?birth=${encodeURIComponent(b)}&gender=${$('hrGender').value}&femaleCadre=${$('hrCadre').value}&year=${encodeURIComponent($('hrYear').value || '')}`);
  $('hrPolicyOut').innerHTML = `<div class="panel m-card"><b>${esc(r.retirement.category)}</b>：原法定 ${r.retirement.originalAge} 岁，延迟 ${r.retirement.delayMonths} 个月 → 退休 ${esc(r.retirement.retirementDate)}；最低缴费 ${r.retirement.minContributionYears} 年。<br>${esc(r.retirement.note)}<br>退休当年最低缴费年限口径：${esc(r.minContribution)}</div>`;
}
async function calcHrBase() {
  const r = await api(`/api/hr-policy?birth=1980-01-01&declaredBase=${encodeURIComponent($('hrBase').value || 0)}&baseMin=${encodeURIComponent($('hrMin').value || 0)}&baseMax=${encodeURIComponent($('hrMax').value || 0)}`);
  $('hrPolicyOut').innerHTML = `<div class="panel m-card">核定基数 <b>${money(r.baseCheck.clamped)}</b>　${esc(r.baseCheck.flag || '申报基数在上下限之间，按申报核定')}</div>`;
}
async function contractExtra() {
  const ts = await api('/api/contract-templates');
  const isOp = ME.role === 'Operator';
  const act = ts.filter(t => t.status === 'Active');
  const catCn = { Labor: '劳动合同', Service: '劳务协议', Sales: '销售', Purchase: '采购', Lease: '租赁', NDA: '保密', Custom: '自定义' };
  return `<h3>合同模板库（可编辑·可自定义·版本入链）</h3>
  ${isOp ? '<div class="row"><button class="blue" onclick="gotoSubmit(\'ContractTemplateSaved\')">新建模板</button><span class="hint">劳动合同模板必含合同期限/劳动报酬/社会保险条款，否则守卫拦截；劳务协议不缴社保、按劳务报酬预扣个税</span></div>' : ''}
  ${table([['template_id', '模板'], ['name', '名称'], ['category', '类别'], ['version', '版本'], ['status', '状态']], act.map(t => Object.assign({}, t, { category: catCn[t.category] || t.category })))}
  ${isOp ? act.map(t => `<div class="row"><b style="min-width:140px">${esc(t.name)} v${t.version}</b>
    <button class="ghost" onclick="editTemplate('${esc(t.template_id)}',${t.version})">编辑出新版本</button>
    <button class="ghost" onclick="gotoSubmit('ContractSigned',{templateId:'${esc(t.template_id)}',templateVersion:${t.version}}')">用此模板签合同</button></div>`).join('') : ''}
  <h4>历史版本（留痕可追溯）</h4>
  ${table([['template_id', '模板'], ['version', '版本'], ['status', '状态'], ['created_at', '生效时间']], ts.filter(t => t.status !== 'Active'))}`;
}
async function editTemplate(id, ver) {
  const b = await api(`/api/contract-template-body?templateId=${encodeURIComponent(id)}&version=${ver}`);
  const meta = (await api('/api/contract-templates')).find(t => t.template_id === id && t.version === ver);
  await gotoSubmit('ContractTemplateSaved', { templateId: id, name: meta ? meta.name : id, category: meta ? meta.category : 'Custom', body: b.body, legalNotes: b.legalNotes });
}
async function archivesExtra() {
  const rs = await api('/api/retention-rules');
  return `<h3>档案保管期限矩阵（法定最低期限）</h3>
  ${table([['rule_id', '编号'], ['category', '档案类别'], ['retention', '保管期限'], ['basis', '依据']], rs)}
  <p class="hint">本系统事件链 Append-Only 不删除；到期销毁须股东会/董事会决议＋销毁清册入链（清册本身永久保管），操作员不得自行删除档案。</p>`;
}
async function taxExtra() {
  const fs = await api('/api/compliance-filings');
  const isOp = ME.role === 'Operator';
  const kCn = { AnnualReport: '工商年报', BeneficialOwner: '受益所有人备案', Publicity: '公示系统公示', TaxRegistration: '税务登记事项', SocialInsurance: '社保登记', ForeignInvestReport: '外商投资信息报告', Dormancy: '歇业备案' };
  return `<h3>工商合规备案台账</h3>
  ${isOp ? `<div class="row"><button class="blue" onclick="gotoSubmit('ComplianceFiled')">录入备案回执</button><button class="ghost" onclick="gotoSubmit('CompanyDormant')">歇业备案(≤3年)</button><button class="ghost" onclick="gotoSubmit('CompanyResume')">恢复营业</button></div>` : ''}
  ${table([['filing_id', '备案号'], ['kind', '类别'], ['ref_year', '年度'], ['ref_id', '引用'], ['filed_on', '备案日'], ['status', '状态']], fs.map(f => Object.assign({}, f, { kind: kCn[f.kind] || f.kind })))}
  <p class="hint">年报每年1-6月；受益所有人备案按央行令第12号；歇业期间仍须年报；回执入链后合规日历自动销项。</p>`;
}
// cap/contract/archives 在 RENDER 对象字面量中定义且不在 MENU_BIZ，可直接包装；
// hr/tax 由下方 MENU_BIZ 循环生成，包装须放在该循环之后，否则会被覆盖
for (const [tab, fn] of [['cap', capExtra], ['contract', contractExtra], ['archives', archivesExtra]]) {
  const base = RENDER[tab];
  RENDER[tab] = async () => { await base(); try { $('tabBody').insertAdjacentHTML('beforeend', await fn()); } catch (e) { $('tabBody').insertAdjacentHTML('beforeend', `<div class="msg err">${esc(e.message)}</div>`); } };
}
const BIZ_LINKS = { stock: ['erp'], prod: ['erp', 'scan'], quality: ['scan'], asset: ['erp', 'fin'], hr: ['pay'], tax: ['fin'], fund: ['fin'], sales: ['scm', 'contract'], supply: ['scm'], logistics: ['scan'], crm: ['sales'], aftersale: ['crm'], budget: ['fin'], project: ['contract'], analytics: ['dash'], org: ['module'], syssec: ['audit'], admin: ['scm'] };
for (const [tab, kinds] of Object.entries(MENU_BIZ)) {
  RENDER[tab] = async () => {
    const links = (BIZ_LINKS[tab] || []).map(t => `<button class="ghost" onclick="openTab('${t}')">${TABS.find(x => x[0] === t)?.[1] || t}</button>`).join(' ');
    $('tabBody').innerHTML = `<h2>${TABS.find(t => t[0] === tab)?.[1] || tab} <button class="ghost" onclick="printReport('${TABS.find(t => t[0] === tab)?.[1] || tab}')">导出本页 PDF</button></h2>` + (links ? `<p class="row">关联视图：${links}</p>` : '') + await bizSection(kinds, '');
  };
}
const baseOrg = RENDER['org'];
RENDER['org'] = async () => {
  await baseOrg();
  if (ME.role === 'Operator') {
    try { $('tabBody').insertAdjacentHTML('beforeend', await orgAccountsPanel()); } catch (e) { }
    try { $('tabBody').insertAdjacentHTML('beforeend', await orgHandoverPanel()); } catch (e) { }
    try { $('tabBody').insertAdjacentHTML('beforeend', await orgEmergencyPanel()); } catch (e) { }
  }
};
// 1.7.2 员工档案入口提示：人力资源页置顶档案管理/空白档案表下载入口
const baseHr = RENDER['hr'];
RENDER['hr'] = async () => {
  await baseHr();
  $('tabBody').insertAdjacentHTML('afterbegin', `<div class="panel"><h3>员工档案入口</h3>
  <p class="hint">全员人员档案（员工/管理层/董事长/股东/监事/操作员）在「企业资源 → 档案管理」：查看全部表单、点击展开详细档案；空白A4档案表可下载打印，填写并贴工作证式相片后高清拍照交操作员上传建档（表内不含登录名/密码字段）。</p>
  <div class="row"><button onclick="openTab('archives')">打开档案管理</button><button class="ghost" onclick="window.open('/archive-form.html','_blank')">下载空白档案表（A4打印）</button></div></div>`);
};
// 2.3.3 人力政策测算面板（延迟退休/缴费年限/社保基数）挂在人力资源页末尾
{
  const prevHr = RENDER['hr'];
  RENDER['hr'] = async () => { await prevHr(); try { $('tabBody').insertAdjacentHTML('beforeend', await hrExtra()); } catch (e) { $('tabBody').insertAdjacentHTML('beforeend', `<div class="msg err">${esc(e.message)}</div>`); } };
}
// 2.3.2 工商合规备案台账挂在税务申报页末尾（MENU_BIZ 通用渲染之后包装）
{
  const prevTax = RENDER['tax'];
  RENDER['tax'] = async () => { await prevTax(); try { $('tabBody').insertAdjacentHTML('beforeend', await taxExtra()); } catch (e) { $('tabBody').insertAdjacentHTML('beforeend', `<div class="msg err">${esc(e.message)}</div>`); } };
}
// 2.0.0 MRP 净需求测算：生产页置顶，订单剩余×BOM−库存→缺料采购建议（只读测算，不下单）
const baseProd = RENDER['prod'];
RENDER['prod'] = async () => {
  await baseProd();
  $('tabBody').insertAdjacentHTML('afterbegin', `<div class="panel"><h3>MRP 缺料测算（只读）</h3>
  <div class="row"><input id="mrpOrder" placeholder="生产订单号，如 PO-1"><button onclick="mrpCalc()">测算缺料与采购估算</button></div>
  <div id="mrpBox"></div>
  <p class="hint">口径：订单未完成数量×单件用量−该物料全部仓库现有库存=缺料；估算金额按移动加权均价。测算不产生任何事件，采购仍走采购申请→审批→订单流程。</p></div>`);
};
async function mrpCalc() {
  try {
    const j = await api('/api/mrp?orderNo=' + encodeURIComponent($('mrpOrder').value));
    $('mrpBox').innerHTML = `<p class="hint">订单 ${esc(j.orderNo)} 未完成 ${j.remain} 件</p>` +
      table([['materialId', '物料'], ['need', '需求'], ['stock', '现有库存'], ['shortQty', '缺料'], ['avgCost', '加权均价'], ['estCost', '采购估算']], j.lines, { avgCost: money, estCost: money }) +
      `<p><b>采购估算合计 ${money(j.totalEstCost)}</b></p>`;
  } catch (e) { $('mrpBox').innerHTML = `<div class="msg err">${esc(e.message)}</div>`; }
}
const baseRes = RENDER['res'];
RENDER['res'] = async () => {
  await baseRes();
  if (['Operator', 'Chairman', 'Director', 'Shareholder', 'Supervisor'].includes(ME.role)) {
    try { $('tabBody').insertAdjacentHTML('beforeend', await emergencyPanel()); } catch (e) { }
    try { $('tabBody').insertAdjacentHTML('beforeend', await templatePanel()); } catch (e) { }
  }
};
// 登录通知事件：治理身份/操作员登录后首页置顶紧急接管待核验提醒
const baseDash = RENDER['dash'];
RENDER['dash'] = async () => {
  await baseDash();
  if (['Operator', 'Chairman', 'Director', 'Shareholder', 'Supervisor'].includes(ME.role)) {
    try {
      const j = await api('/api/emergency/cases');
      const pend = (j.cases || []).filter(c => c.status === 'Pending');
      if (pend.length) $('tabBody').insertAdjacentHTML('afterbegin', `<div class="panel" style="border:1px solid var(--warn)"><h3>⚠ 紧急接管通知事件（${pend.length} 件待核验）</h3><p class="hint">紧急接管申请已入链，现任操作员高风险权限与会话已暂停。请到「治理议事→紧急接管案件」执行通过或驳回；须董事长/股东/监事等治理身份联合通过后，继任者方可成为新的唯一操作员。</p><button onclick="openTab('res')">前往核验</button></div>`);
    } catch (e) { }
  }
};

// ---------- 1.5.0 个人资料自维护 / 操作员交接 / 紧急接管 ----------
async function saveIdentity() {
  const op = await askOp();
  if (!op) { $('acIdMsg').className = 'msg err'; $('acIdMsg').textContent = '已取消：资料修改需本人操作密码二次核验'; return; }
  const body = { opSecret: op, bankAccount: $('acBank').value.trim(), socialAccount: $('acSocial').value.trim() };
  const rn = $('acRealName').value.trim(); if (rn) body.realName = rn;
  const idn = $('acIdNumber').value.trim(); if (idn) body.idNumber = idn;
  try { await api('/api/my-profile', 'POST', body); $('acIdMsg').className = 'msg ok'; $('acIdMsg').textContent = '已核验保存并入链留痕'; openTab('account'); }
  catch (e) { $('acIdMsg').className = 'msg err'; $('acIdMsg').textContent = e.message; }
}
async function saveContact() {
  try {
    await api('/api/my-profile', 'POST', { wechat: $('acWechat').value.trim(), alipay: $('acAlipay').value.trim(), dingtalk: $('acDingtalk').value.trim(), email: $('acEmail').value.trim() });
    $('acCtMsg').className = 'msg ok'; $('acCtMsg').textContent = '已保存并入链留痕';
  } catch (e) { $('acCtMsg').className = 'msg err'; $('acCtMsg').textContent = e.message; }
}
async function hoAccept(id) { try { await api('/api/handover-accept', 'POST', { handoverId: id }); openTab('account'); } catch (e) { alert(e.message); } }
async function hoCancel(id) { if (!confirm('撤销该交接单？原操作员权限不变。')) return; try { await api('/api/handover-cancel', 'POST', { handoverId: id }); openTab('account'); } catch (e) { alert(e.message); } }
async function hoComplete(id) {
  const op = await askOp(); if (!op) return;
  try { await api('/api/handover-complete', 'POST', { handoverId: id, opSecret: op }); alert('交接完成：原操作员会话已撤销、待办已转交、历史保留。请以新操作员身份重新登录。'); logout(); }
  catch (e) { alert(e.message); }
}
async function hoStart() {
  const op = await askOp(); if (!op) return;
  const f = $('hoFile').files[0];
  if (!f) { alert('请上传交接授权书/交接清单（凡变更必有依据）'); return; }
  const fd = new FormData(); fd.append('file', f);
  const r = await fetch('/api/evidence', { method: 'POST', headers: { 'Authorization': 'Bearer ' + TOKEN }, body: fd });
  const j = await r.json(); if (!r.ok) { alert(j.error); return; }
  const payload = { effectiveAt: $('hoAt').value ? new Date($('hoAt').value).toISOString() : new Date().toISOString(), note: $('hoNote').value };
  if ($('hoTo').value === '__new') payload.successor = { username: $('hoUn').value.trim(), realName: $('hoRn').value.trim(), idNumber: $('hoId').value.trim() };
  else payload.toUserId = $('hoTo').value;
  try {
    const j2 = await api('/api/handover', 'POST', { payload, resolutionNo: $('hoRes').value || null, evidence: [{ name: j.fileName, hash: j.hash }], opSecret: op });
    alert('交接已发起：' + j2.handoverId + '。接任者须本人登录确认接任，并于生效时点完成切换；新人员经邀请链接自设凭据。');
    openTab('org');
  } catch (e) { alert(e.message); }
}
async function orgHandoverPanel() {
  const [as, hs] = await Promise.all([api('/api/accounts'), api('/api/handovers')]);
  return `<div class="panel"><h3>操作员交接（不清库 · 不删原账号 · 不继承密码 · 不共用账号）</h3>
  <p class="hint">流程：发起交接（授权文件；多元主体另须 OperatorHandover 决议）→ 接任者本人确认 → 约定生效时点完成切换 → 原操作员会话/设备凭据撤销、转 FormerOperator、历史仍归属本人、待办转交。企业数据完整保留。</p>
  <div class="grid2">
    <div><label>接任者</label><select id="hoTo">${as.filter(a => a.role !== 'Operator' && a.status === 'Active').map(a => `<option value="${esc(a.user_id)}">${esc(a.display_name)}（${esc(a.user_id)}）</option>`).join('')}<option value="__new">邀请新人员（链接自设凭据）</option></select></div>
    <div><label>权限切换生效时点</label><input id="hoAt" type="datetime-local"></div>
    <div><label>新人员登录名</label><input id="hoUn" placeholder="邀请新人员时填"></div>
    <div><label>新人员真实姓名</label><input id="hoRn"></div>
    <div><label>新人员身份证号</label><input id="hoId" maxlength="18"></div>
    <div><label>交接决议编号（多元主体必填）</label><input id="hoRes" placeholder="RES-…（OperatorHandover）"></div>
  </div>
  <div class="row"><input id="hoNote" placeholder="交接说明" style="flex:1"><input type="file" id="hoFile"><button onclick="hoStart()">发起交接（二次认证）</button></div>
  ${hs.length ? table([['handover_id', '交接单'], ['from_user', '原操作员'], ['to_user', '接任者'], ['status', '状态'], ['effective_at', '生效时点']], hs, { status: v => tag(v, { Pending: 'warn', Accepted: 'warn', Closed: 'ok', Cancelled: 'dim' }) }) : ''}</div>`;
}
async function orgEmergencyPanel() {
  const ec = await api('/api/emergency-contact');
  return `<div class="panel"><h3>紧急联系人登记（不自动取得任何系统权限）</h3>
  <p class="hint">仅用于操作员失联/重病/失能/去世时的紧急接管申请通道；申请须核验登记姓名+联系方式，接管须法律身份与实际授权材料核验。</p>
  <div class="grid2">
    <div><label>姓名</label><input id="ecName2" value="${esc(ec.name || '')}"></div>
    <div><label>关系</label><input id="ecRel2" value="${esc(ec.relation || '')}"></div>
    <div><label>联系方式</label><input id="ecPhone2" value="${esc(ec.phone || '')}"></div>
    <div><label>备用渠道</label><input id="ecBackup2" value="${esc(ec.backup || '')}"></div>
    <div><label>有权发起紧急接管</label><select id="ecCan2"><option value="1" ${ec.canInitiate ? 'selected' : ''}>是</option><option value="0" ${!ec.canInitiate ? 'selected' : ''}>否</option></select></div>
    <div><label>需核验文件</label><input id="ecDocs2" value="${esc(ec.docs || '')}"></div>
  </div>
  <div class="row"><input type="file" id="ecFile"><button onclick="ecSave()">变更登记（二次认证）</button></div><p id="ecMsg" class="msg"></p></div>`;
}
async function ecSave() {
  const op = await askOp(); if (!op) return;
  const f = $('ecFile').files[0];
  if (!f) { $('ecMsg').className = 'msg err'; $('ecMsg').textContent = '请上传变更依据'; return; }
  const fd = new FormData(); fd.append('file', f);
  const r = await fetch('/api/evidence', { method: 'POST', headers: { 'Authorization': 'Bearer ' + TOKEN }, body: fd });
  const j = await r.json(); if (!r.ok) { $('ecMsg').className = 'msg err'; $('ecMsg').textContent = j.error; return; }
  try {
    await api('/api/emergency-contact', 'POST', {
      contact: { name: $('ecName2').value.trim(), relation: $('ecRel2').value.trim(), phone: $('ecPhone2').value.trim(), backup: $('ecBackup2').value.trim(), canInitiate: $('ecCan2').value === '1', docs: $('ecDocs2').value.trim() },
      evidence: [{ name: j.fileName, hash: j.hash }], opSecret: op
    });
    $('ecMsg').className = 'msg ok'; $('ecMsg').textContent = '已变更并入链留痕';
  } catch (e) { $('ecMsg').className = 'msg err'; $('ecMsg').textContent = e.message; }
}
async function emergencyPanel() {
  const j = await api('/api/emergency/cases');
  const cs = j.cases || [], req = j.required || [];
  const votes = r => { const a = r.approvals; try { return typeof a === 'string' ? JSON.parse(a || '{}') : (a || {}); } catch (e) { return {}; } };
  const progress = r => {
    const a = votes(r);
    const yes = req.filter(u => a[u.user_id] && a[u.user_id].approve).length;
    const names = req.map(u => `${esc(u.display_name || u.user_id)}(${u.role})：${a[u.user_id] ? (a[u.user_id].approve ? '通过' : '驳回') : '待核验'}`).join('；');
    return `<b>${yes}/${req.length}</b><br><span class="hint">${names || '无在世治理身份（联系人令牌通道）'}</span>`;
  };
  return `<div class="panel"><h3>紧急接管案件（法律身份+实际授权核验 · 接管≠数据重置）</h3>
  <p class="hint">申请入链后操作员高风险权限与会话暂停，相关治理账号登录即收到通知事件；须董事长/股东/监事等在世治理身份<b>联合通过</b>（一人一票、全部通过）继任者方可成为新的唯一操作员；任一驳回即解除操作员冻结。批准须附继承/授权/登记变更等法律材料；继任者经一次性链接自设凭据后就任，原操作员历史永久保留。</p>` +
    (cs.length ? table([['case_id', '案件'], ['applicant_name', '申请人'], ['relation', '关系'], ['reason', '事由'], ['status', '状态'], ['approvals', '联合核验进度'], ['successor_user_id', '继任者']], cs,
      {
        status: v => tag(v, { Pending: 'warn', Approved: 'warn', Closed: 'ok', Rejected: 'dim' }),
        approvals: (v, r) => progress(r),
        case_id: (v, r) => esc(v) + (r.status === 'Pending' && req.some(u => u.user_id === ME.userId) && !votes(r)[ME.userId] ? ` <button class="ghost" onclick="emReview('${esc(v)}',true)">通过</button><button class="ghost" onclick="emReview('${esc(v)}',false)">驳回</button>` : '')
      })
      : '<p class="hint">暂无案件。</p>') +
    `<div class="row"><input id="emLegalFile" type="file"><span class="hint">通过时上传法律核验材料（入链存证）</span></div><p id="emMsg" class="msg"></p></div>`;
}
async function emReview(cid, approve) {
  let legal = [];
  if (approve) {
    const f = $('emLegalFile')?.files?.[0];
    if (!f) { $('emMsg').className = 'msg err'; $('emMsg').textContent = '批准须先上传法律核验材料'; return; }
    const fd = new FormData(); fd.append('file', f);
    const r = await fetch('/api/evidence', { method: 'POST', headers: { 'Authorization': 'Bearer ' + TOKEN }, body: fd });
    const j = await r.json(); if (!r.ok) { $('emMsg').className = 'msg err'; $('emMsg').textContent = j.error; return; }
    legal = [{ name: j.fileName, hash: j.hash }];
  }
  try {
    const j2 = await api('/api/emergency/review', 'POST', { caseId: cid, approve, legalRefs: legal, note: '' });
    if (j2.inviteLink) prompt('联合核验通过。继任者一次性激活链接（复制交付本人自设凭据）：', location.origin + j2.inviteLink);
    else alert(`核验意见已入链：案件状态 ${j2.status}，联合核验进度 ${j2.approved}/${j2.required}（须全部通过继任者方可就任）`);
    openTab('res');
  } catch (e) { $('emMsg').className = 'msg err'; $('emMsg').textContent = e.message; }
}
// 公开紧急接管申请（登录页入口）：材料客户端哈希入链，原件核验时线下提交
async function fileHash(f) {
  const buf = await f.arrayBuffer();
  const h = await crypto.subtle.digest('SHA-256', buf);
  return [...new Uint8Array(h)].map(b => b.toString(16).padStart(2, '0')).join('');
}
let EM_CASE = null, EM_TOKEN = null;
function showEmergency() {
  let v = document.getElementById('emView');
  if (!v) { v = document.createElement('div'); v.id = 'emView'; v.className = 'panel narrow'; document.body.appendChild(v); }
  $('authView').style.display = 'none'; v.style.display = 'block';
  v.innerHTML = `<h2>紧急接管申请</h2>
  <p class="hint">仅设立时登记且被授权的紧急联系人可申请。申请入链后暂停现任操作员高风险权限与会话；核验须死亡/失能证明与继承/授权法律材料；紧急联系人不自动成为操作员、不自动取得数据查看权。接管不清空企业数据。<br><b>申请后的行为：</b>须董事长、股东、监事等相关治理身份联合核验通过后，继任者方可成为正式的新的唯一操作员；董事长、股东、监事等相关账号登录后会收到紧急接管的通知事件，并在「治理议事→紧急接管案件」执行通过或驳回（一人一票，任一驳回即解除操作员冻结）。</p>
  <div class="grid2">
    <div><label>登记紧急联系人姓名</label><input id="emCn"></div>
    <div><label>登记联系方式</label><input id="emCp"></div>
    <div><label>申请人姓名</label><input id="emAn"></div>
    <div><label>与操作员关系</label><input id="emRel"></div>
    <div><label>事由</label><input id="emReason" placeholder="失联/重病/失能/去世"></div>
    <div><label>继任者登录名</label><input id="emUn"></div>
    <div><label>继任者真实姓名</label><input id="emRn"></div>
    <div><label>继任者身份证号</label><input id="emId" maxlength="18"></div>
  </div>
  <div class="row"><input type="file" id="emProof"><span class="hint">死亡/失能证明等（哈希入链，原件核验时线下提交）</span></div>
  <div class="row"><input type="file" id="emPhoto" accept="image/*"><input type="file" id="emIdF" accept="image/*"><input type="file" id="emIdB" accept="image/*"></div>
  <p class="hint">继任者个人相片（工作证式）与身份证前后照：请上传原件高清照片，<b>不要上传AI生成或美颜等处理过的相片</b>；哈希入链、原件核验时线下提交。</p>
  <button onclick="emSubmit()">提交申请</button>
  <div id="emOut" class="msg"></div>
  <div id="emReviewBox" style="display:none">
    <h3>核验（企业无其他在世治理身份：联系人凭一次性令牌提交法律材料）</h3>
    <div class="row"><input type="file" id="emLegal2"><button onclick="emTokenReview()">提交核验材料并批准</button></div>
  </div>
  <button class="ghost" onclick="document.getElementById('emView').style.display='none';$('authView').style.display='block';">← 返回登录</button>`;
}
async function emSubmit() {
  const f = $('emProof').files[0];
  if (!f) { $('emOut').className = 'msg err'; $('emOut').textContent = '请上传证明材料'; return; }
  const hash = await fileHash(f);
  const ph = $('emPhoto').files[0], idf = $('emIdF').files[0], idb = $('emIdB').files[0];
  try {
    const j = await api('/api/emergency/request', 'POST', {
      contactName: $('emCn').value.trim(), contactPhone: $('emCp').value.trim(), applicantName: $('emAn').value.trim(),
      relation: $('emRel').value.trim(), reason: $('emReason').value.trim(),
      successor: {
        username: $('emUn').value.trim(), realName: $('emRn').value.trim(), idNumber: $('emId').value.trim(),
        photoHash: ph ? await fileHash(ph) : '', idFrontHash: idf ? await fileHash(idf) : '', idBackHash: idb ? await fileHash(idb) : ''
      },
      proof: [{ name: f.name, hash }]
    });
    EM_CASE = j.caseId; EM_TOKEN = j.reviewToken;
    $('emOut').className = 'msg ok';
    $('emOut').textContent = j.reviewByGovernance
      ? `申请已入链 ${j.caseId}：操作员高风险权限已暂停。请通知在世治理身份（股东/董事/监事）登录「决议→紧急接管案件」核验。`
      : `申请已入链 ${j.caseId}：操作员高风险权限已暂停。企业无其他在世治理身份：请在下方凭一次性令牌提交法律核验材料。`;
    if (j.reviewToken) $('emReviewBox').style.display = 'block';
  } catch (e) { $('emOut').className = 'msg err'; $('emOut').textContent = e.message; }
}
async function emTokenReview() {
  const f = $('emLegal2').files[0];
  if (!f) { alert('请上传法律核验材料'); return; }
  const hash = await fileHash(f);
  try {
    const j = await api('/api/emergency/review', 'POST', { caseId: EM_CASE, approve: true, reviewToken: EM_TOKEN, legalRefs: [{ name: f.name, hash }] });
    if (j.inviteLink) prompt('核验批准。继任者一次性激活链接（复制交付本人自设凭据后完成接管）：', location.origin + j.inviteLink);
    else alert('核验批准：继任者经一次性激活链接自设凭据后就任。');
  } catch (e) { alert(e.message); }
}

// ---------- 商业授权阶段界面（注入包生效；干净包社区模式零影响） ----------
let LIC = null;
function licOverlay() {
  // 篡改/删除授权组件：全屏弹窗不可关闭，必须回平台拿完整包
  if (document.getElementById('licTamper')) return;
  const d = document.createElement('div');
  d.id = 'licTamper';
  d.style.cssText = 'position:fixed;inset:0;z-index:99999;background:rgba(20,0,0,.92);color:#fff;display:flex;align-items:center;justify-content:center;text-align:center;padding:24px';
  d.innerHTML = `<div style="max-width:560px"><h2 style="color:#ff8a80">检测到代码篡改或授权组件被删除</h2><p>本部署授权已冻结，弹窗无法关闭。请到数字刻栈平台重新下载完整安装包覆盖部署，或联系平台管理员。</p><p><a href="${esc(LIC?.renewUrl || 'https://sz.djkz.top')}" target="_blank" style="color:#8c9eff">前往数字刻栈获取完整包</a></p></div>`;
  document.body.appendChild(d);
  new MutationObserver(() => { if (!document.getElementById('licTamper')) document.body.appendChild(d); }).observe(document.body, { childList: true });
}
function licChip(p) {
  const el = $('licChip'); if (!el) return;
  if (!p.injected) { el.innerHTML = ''; return; }
  const renew = p.renewUrl ? `<a href="${esc(p.renewUrl)}" target="_blank" style="color:inherit;text-decoration:underline">续费</a>` : '';
  if (p.tampered) { el.innerHTML = '<span class="tag err">授权冻结</span>'; return; }
  if (p.status === 'valid' && p.daysLeft !== null && p.daysLeft <= p.warningDays)
    el.innerHTML = `<span class="tag warn">授权剩 ${p.daysLeft} 天 ${renew}</span>`;
  else if (p.status === 'valid')
    el.innerHTML = `<span class="tag ok">授权有效 · ${esc((p.expiresAt || '').slice(0, 10))} 到期</span>`;
  else if (p.status === 'grace')
    el.innerHTML = '<span class="tag warn">离线宽限中</span>';
  else if (p.status === 'expired' || p.status === 'offline_expired')
    el.innerHTML = `<span class="tag err">授权已过期 ${renew}</span>`;
  else el.innerHTML = `<span class="tag err">授权无效 ${renew}</span>`;
}
function licActivateView(p) {
  $('authView').style.display = 'none'; const sv3 = document.getElementById('setupView'); if (sv3) sv3.style.display = 'none'; $('mainView').style.display = 'none';
  let v = document.getElementById('licView');
  if (!v) { v = document.createElement('div'); v.id = 'licView'; v.className = 'panel narrow'; document.body.appendChild(v); }
  v.style.display = 'block';
  const expired = p.status === 'expired' || p.status === 'offline_expired';
  v.innerHTML = `<h2>${expired ? '授权已过期' : '激活授权'}</h2>
    <div class="msg ${expired ? 'err' : 'warn'}">${esc(p.message || '')}${expired ? ' 请续费后输入新证书。' : ' 本产品需输入授权证书激活后才会开放后台（含登录）。'}</div>
    <p><input id="licKey" placeholder="授权证书密钥，如 SP03-XXXX-XXXX-XXXX" style="width:100%"></p>
    <p><button onclick="licActivate()">激活授权</button>
    ${p.renewUrl ? `<a href="${esc(p.renewUrl)}" target="_blank"><button class="ghost">${expired ? '去续费/购买' : '去购买/续费'}</button></a>` : ''}</p>
    <div id="licMsg" class="msg"></div>`;
}
async function licActivate() {
  try {
    const r = await fetch('/api/license-activate', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ key: $('licKey').value.trim() }) });
    const j = await r.json();
    if (!r.ok) throw new Error(j.error || '激活失败');
    location.reload();
  } catch (e) { $('licMsg').className = 'msg err'; $('licMsg').textContent = e.message; }
}
async function licenseGate() {
  try { LIC = await (await fetch('/api/license-public')).json(); } catch { return true; }
  if (LIC.tampered) { licOverlay(); return false; }
  licChip(LIC);
  if (LIC.injected && LIC.uiLocked) { licActivateView(LIC); return false; }
  setInterval(async () => { try { const p = await (await fetch('/api/license-public')).json(); LIC = p; if (p.tampered) licOverlay(); else licChip(p); } catch {} }, 300000);
  return true;
}
(async () => { if (await licenseGate() && TOKEN) boot(); })();

// ---------- 1.6.0 人员档案 / 档案表模板 / 线上手写签名 ----------
async function viewEvidence(hash, title) {
  try {
    const r = await fetch('/api/evidence-file?hash=' + hash, { headers: { 'Authorization': 'Bearer ' + TOKEN } });
    if (!r.ok) throw new Error('依据文件不可读');
    const url = URL.createObjectURL(await r.blob());
    $('modalTitle').textContent = title || '依据原件';
    $('modalBody').innerHTML = `<img src="${url}" style="max-width:100%;max-height:70vh" alt="依据原件">`;
    $('modal').style.display = 'flex';
  } catch (e) { alert(e.message); }
}
function arPhotoBtn(hash, label) { return hash ? `<button class="ghost" onclick="viewEvidence('${esc(hash)}','${esc(label)}')">查看${esc(label)}</button>` : '<span class="hint">未上传</span>'; }
function archiveTableHtml(d, self) {
  const a = d.archive;
  const row = (k, v) => `<tr><td style="width:130px"><b>${k}</b></td><td>${v ?? ''}</td></tr>`;
  return `<table>
  ${row('个人相片', arPhotoBtn(a.photo_hash, '个人相片') + ' <span class="hint">工作证式本人近照；禁止AI生成/美颜处理照</span>')}
  ${row('姓名', esc(a.name))}${row('性别', esc(a.gender || ''))}${row('编号', esc(a.emp_no || ''))}
  ${row('登录名', esc(a.user_id || '（无账号·员工档案）'))}
  ${row('登录密码/操作密码', '<span class="hint">仅本人自设自改，任何人不可查看（哈希存证）</span>')}
  ${row('身份证相片', arPhotoBtn(a.id_front_hash, '身份证人像面') + ' ' + arPhotoBtn(a.id_back_hash, '身份证国徽面'))}
  ${row('身份证号', esc(d.idMasked || ''))}
  ${row('家庭住址', esc(a.home_address || ''))}${row('常用手机号', esc(a.phone || ''))}${row('邮箱', esc(a.email || ''))}
  ${row('钉钉', esc(a.dingtalk || ''))}${row('微信号', esc(a.wechat || ''))}${row('支付宝', esc(a.alipay || ''))}
  ${row('是否持有股份', d.shares.length ? table([['party_id', '主体'], ['subscribed', '认缴'], ['paid_in', '实缴'], ['status', '状态']], d.shares) : '无持股（只读联动股权结构）')}
  ${row('销售绩效明细', d.commissions.length ? table([['period', '期间'], ['order_id', '订单'], ['amount', '提成'], ['status', '状态'], ['rule_ref', '规则']], d.commissions) : '暂无提成记录（只读联动销售）')}
  ${row('工资情况', d.payroll.length ? table([['period', '期间'], ['gross', '应发'], ['si_personal', '社保个人'], ['iit', '个税'], ['net', '实发']], d.payroll) + '<span class="hint">底薪/提成结构见推导明细与薪酬规则（只读）</span>' : '暂无算薪记录（只读联动薪酬）')}
  ${row('社保情况', `参保城市 ${esc(d.social.city || '')} · 社保账号 ${esc(d.social.account || '')} · 最近个人缴纳 ${d.social.siPersonalLatest ?? '—'}`)}
  ${row('工资银行账号', esc(d.bankMasked || ''))}
  ${row('自身特长优势', esc(a.strengths || ''))}
  ${row('所属部门', esc(a.department || ''))}${row('职位', esc(a.position || ''))}${row('职位权限介绍', esc(a.position_desc || ''))}
  ${row('入职时间', esc(a.hire_date || ''))}${row('离职时间', esc(a.leave_date || '—'))}
  ${row('档案状态', tag(a.status, { Active: 'ok', Archived: 'dim' }) + (a.retained_until ? ` 保留至 ${esc(a.retained_until)}` : ''))}
  </table>`;
}
async function loadMyArchive() {
  const rows = await api('/api/archives');
  const mine = rows.find(r => r.user_id === ME.userId);
  if (!mine) { $('acArBox').innerHTML = '尚未建档：请操作员在「企业资源→档案管理」上传档案表照片建档。'; return; }
  const d = await api('/api/archives/detail?id=' + mine.archive_id);
  $('acArBox').innerHTML = archiveTableHtml(d, true) + `
  <p class="hint"><a href="/archive-form.html" target="_blank">下载空白A4档案表</a>（群里分发·填写贴工作证式相片后高清拍照交操作员录入；表内不含登录名/登录密码/操作密码）</p>
  <div class="card"><h4>修改联系方式/特长（本人自行修改）</h4><div class="grid2">
    <div><label>常用手机号</label><input id="arPhone" value="${esc(d.archive.phone || '')}"></div>
    <div><label>家庭住址</label><input id="arAddr" value="${esc(d.archive.home_address || '')}"></div>
    <div><label>邮箱</label><input id="arEmail" value="${esc(d.archive.email || '')}"></div>
    <div><label>钉钉</label><input id="arDt" value="${esc(d.archive.dingtalk || '')}"></div>
    <div><label>微信</label><input id="arWx" value="${esc(d.archive.wechat || '')}"></div>
    <div><label>支付宝</label><input id="arAli" value="${esc(d.archive.alipay || '')}"></div>
    <div><label>特长优势</label><input id="arStr" value="${esc(d.archive.strengths || '')}"></div>
  </div><button onclick="saveArContact('${esc(mine.archive_id)}',true)">保存</button><p id="arCtMsg" class="msg"></p></div>
  <div class="card"><h4>更新个人相片/身份证照（本人·操作密码二次核验）</h4>
  <p class="hint">请上传工作证式本人近照与身份证前后照原件高清照片；不要上传AI生成或美颜等处理过的相片。</p>
  <div class="row"><input type="file" id="arPhoto" accept="image/*"><input type="file" id="arIdF" accept="image/*"><input type="file" id="arIdB" accept="image/*"></div>
  <div class="row"><input id="arIdOp" type="password" placeholder="操作密码"><button onclick="saveArIdentity('${esc(mine.archive_id)}',true)">核验并更新</button></div><p id="arIdMsg" class="msg"></p></div>
  <p class="hint">部门/职位/编号/入离职等雇佣敏感字段：由操作员凭线上通过决议变更；占股/分红明细只读联动，变更走股权/分红决议。</p>`;
}
async function openArchive(id) {
  const d = await api('/api/archives/detail?id=' + id);
  $('modalTitle').textContent = '详细档案 · ' + d.archive.name;
  let h = archiveTableHtml(d, d.canEditSelf);
  if (d.canEditSelf) h += `<div class="card"><h4>修改本人联系方式</h4><div class="grid2">
    <div><label>手机号</label><input id="arPhone" value="${esc(d.archive.phone || '')}"></div>
    <div><label>住址</label><input id="arAddr" value="${esc(d.archive.home_address || '')}"></div>
    <div><label>邮箱</label><input id="arEmail" value="${esc(d.archive.email || '')}"></div>
    <div><label>钉钉</label><input id="arDt" value="${esc(d.archive.dingtalk || '')}"></div>
    <div><label>微信</label><input id="arWx" value="${esc(d.archive.wechat || '')}"></div>
    <div><label>支付宝</label><input id="arAli" value="${esc(d.archive.alipay || '')}"></div>
    <div><label>特长</label><input id="arStr" value="${esc(d.archive.strengths || '')}"></div></div>
    <button onclick="saveArContact('${esc(id)}',true)">保存</button><p id="arCtMsg" class="msg"></p></div>`;
  if (d.isOperator) h += `<div class="card"><h4>操作员维护（雇佣敏感字段须线上决议）</h4>
    <div class="grid2">
    <div><label>部门</label><input id="arDep" value="${esc(d.archive.department || '')}"></div>
    <div><label>职位</label><input id="arPos" value="${esc(d.archive.position || '')}"></div>
    <div><label>职位权限介绍</label><input id="arPd" value="${esc(d.archive.position_desc || '')}"></div>
    <div><label>编号</label><input id="arNo" value="${esc(d.archive.emp_no || '')}"></div>
    <div><label>入职日期</label><input id="arHire" type="date" value="${esc(d.archive.hire_date || '')}"></div>
    <div><label>离职日期（留空=在职）</label><input id="arLeave" type="date" value="${esc(d.archive.leave_date || '')}"></div>
    <div><label>决议编号（已通过·HR类）</label><input id="arRes" placeholder="RES-…"></div>
    <div><label>社保账号</label><input id="arSa" value="${esc(d.archive.social_account || '')}"></div>
    <div><label>工资银行账号</label><input id="arBa" value="${esc(d.archive.bank_account || '')}"></div>
    </div><div class="row"><input type="file" id="arEvFile"><button class="ghost" onclick="arUploadEv()">上传依据</button><span id="arEvList" class="hint"></span></div>
    <button onclick="saveArEmployment('${esc(id)}')">凭决议变更雇佣信息</button><button class="ghost" onclick="arPropose('${esc(id)}')">发起雇佣变更议案（HR·股东会）</button><p id="arEmMsg" class="msg"></p></div>`;
  $('modalBody').innerHTML = h; $('modal').style.display = 'flex';
}
let AR_EV = [];
async function arPropose(id) {
  try {
    const no = 'RES-AR-' + Date.now().toString(36).toUpperCase();
    const ev = AR_EV.length ? AR_EV : [{ name: '雇佣变更议案说明', hash: await fileHash(new File(['雇佣信息变更议案 · 档案 ' + id], '议案说明.txt')) }];
    await api('/api/events', 'POST', { type: 'ResolutionProposed', payload: { resolutionNo: no, title: '人员雇佣信息变更议案（档案 ' + id + '）', kind: 'HR', body: 'Shareholders', params: { archiveId: id } }, evidence: ev });
    $('arRes').value = no;
    $('arEmMsg').className = 'msg ok'; $('arEmMsg').textContent = '议案 ' + no + ' 已发起：请股东/董事/监事在「决议」页表决（赞成须手写签名），通过后回此处凭决议执行。';
  } catch (e) { $('arEmMsg').className = 'msg err'; $('arEmMsg').textContent = e.message; }
}
async function arUploadEv() {
  const f = $('arEvFile').files[0]; if (!f) return;
  const fd = new FormData(); fd.append('file', f);
  const r = await fetch('/api/evidence', { method: 'POST', headers: { 'Authorization': 'Bearer ' + TOKEN }, body: fd });
  const j = await r.json(); if (!r.ok) { alert(j.error); return; }
  AR_EV.push({ name: j.fileName, hash: j.hash }); $('arEvList').textContent = AR_EV.map(x => x.name).join('、');
}
async function saveArContact(id, self) {
  const fields = { phone: $('arPhone').value, homeAddress: $('arAddr').value, email: $('arEmail').value, dingtalk: $('arDt').value, wechat: $('arWx').value, alipay: $('arAli').value, strengths: $('arStr').value };
  try {
    await api('/api/archive/contact', 'POST', { payload: self ? { userId: ME.userId, fields } : { archiveId: id, fields } });
    $('arCtMsg').className = 'msg ok'; $('arCtMsg').textContent = '已保存并入链留痕';
  } catch (e) { $('arCtMsg').className = 'msg err'; $('arCtMsg').textContent = e.message; }
}
async function saveArIdentity(id, self) {
  try {
    const up = async (inp) => { const f = $(inp).files[0]; if (!f) return null; const fd = new FormData(); fd.append('file', f); const r = await fetch('/api/evidence', { method: 'POST', headers: { 'Authorization': 'Bearer ' + TOKEN }, body: fd }); const j = await r.json(); if (!r.ok) throw new Error(j.error); return j.hash; };
    const ph = await up('arPhoto'), idf = await up('arIdF'), idb = await up('arIdB');
    if (!ph && !idf && !idb) throw new Error('请选择要更新的相片');
    const evidence = [ph, idf, idb].filter(Boolean).map(h => ({ name: '档案相片', hash: h }));
    await api('/api/archive/identity', 'POST', { payload: { userId: ME.userId, archiveId: id, photoHash: ph, idFrontHash: idf, idBackHash: idb }, opSecret: $('arIdOp').value, evidence });
    $('arIdMsg').className = 'msg ok'; $('arIdMsg').textContent = '相片已更新入链（哈希存证）';
  } catch (e) { $('arIdMsg').className = 'msg err'; $('arIdMsg').textContent = e.message; }
}
async function saveArEmployment(id) {
  try {
    const payload = { archiveId: id, department: $('arDep').value, position: $('arPos').value, positionDesc: $('arPd').value, empNo: $('arNo').value, hireDate: $('arHire').value, leaveDate: $('arLeave').value, socialAccount: $('arSa').value, bankAccount: $('arBa').value };
    await api('/api/archive/employment', 'POST', { resolutionNo: $('arRes').value, payload, evidence: AR_EV });
    $('arEmMsg').className = 'msg ok'; $('arEmMsg').textContent = '已凭决议变更入链'; AR_EV = [];
  } catch (e) { $('arEmMsg').className = 'msg err'; $('arEmMsg').textContent = e.message; }
}
function showArCreate() {
  $('arCreateBox').innerHTML = `<div class="card"><h4>上传档案表·录入建档（操作员）</h4>
  <p class="hint">流程：员工/管理层从群里下载空白A4档案表 → 填写并贴相片 → 高清拍照交操作员 → 此处上传表格照片与证件照 → 对照照片结构化录入（OCR引擎预留接口，当前为对照录入）→ 提交建档入链。</p>
  <div class="row"><input type="file" id="acFormPhoto" accept="image/*"><span class="hint">填写后的档案表高清照片</span></div>
  <div class="row"><input type="file" id="acPhoto" accept="image/*"><input type="file" id="acIdF" accept="image/*"><input type="file" id="acIdB" accept="image/*"><span class="hint">个人相片/身份证前后照（禁止AI/美颜照）</span></div>
  <div class="grid2">
    <div><label>类别</label><select id="acSubType"><option value="Employee">员工（无账号）</option><option value="Account">账号持有人</option></select></div>
    <div><label>登录名（账号持有人填）</label><input id="acSubUser"></div>
    <div><label>员工编号（员工填）</label><input id="acSubEmp"></div>
    <div><label>姓名</label><input id="acName"></div>
    <div><label>性别</label><select id="acGender"><option value="">未填</option><option>男</option><option>女</option></select></div>
    <div><label>身份证号</label><input id="acIdNum" maxlength="18"></div>
    <div><label>部门</label><input id="acDep"></div>
    <div><label>职位</label><input id="acPos"></div>
    <div><label>入职日期</label><input id="acHire" type="date"></div>
    <div><label>手机号</label><input id="acPhone2"></div>
    <div><label>住址</label><input id="acAddr2"></div>
    <div><label>社保账号</label><input id="acSa2"></div>
    <div><label>工资银行账号</label><input id="acBa2"></div>
    <div><label>特长优势</label><input id="acStr2"></div>
  </div>
  <button onclick="arCreate()">提交建档（入链）</button><p id="acCreateMsg" class="msg"></p></div>`;
}
async function arCreate() {
  try {
    const up = async (inp) => { const f = $(inp).files[0]; if (!f) return null; const fd = new FormData(); fd.append('file', f); const r = await fetch('/api/evidence', { method: 'POST', headers: { 'Authorization': 'Bearer ' + TOKEN }, body: fd }); const j = await r.json(); if (!r.ok) throw new Error(j.error); return { name: j.fileName, hash: j.hash }; };
    const form = await up('acFormPhoto'); if (!form) throw new Error('须上传填写后的档案表照片');
    const ph = await up('acPhoto'), idf = await up('acIdF'), idb = await up('acIdB');
    const evidence = [form, ph, idf, idb].filter(Boolean);
    const payload = {
      subject: { type: $('acSubType').value, userId: $('acSubUser').value || null, employeeId: $('acSubEmp').value || null },
      name: $('acName').value, gender: $('acGender').value, idNumber: $('acIdNum').value,
      department: $('acDep').value, position: $('acPos').value, hireDate: $('acHire').value,
      phone: $('acPhone2').value, homeAddress: $('acAddr2').value, socialAccount: $('acSa2').value, bankAccount: $('acBa2').value, strengths: $('acStr2').value,
      photoHash: ph?.hash || '', idFrontHash: idf?.hash || '', idBackHash: idb?.hash || ''
    };
    const j = await api('/api/archive/create', 'POST', { payload, evidence });
    $('acCreateMsg').className = 'msg ok'; $('acCreateMsg').textContent = '建档入链 ' + j.archiveId + '（哈希 ' + j.hash.slice(0, 16) + '…）';
    openTab('archives');
  } catch (e) { $('acCreateMsg').className = 'msg err'; $('acCreateMsg').textContent = e.message; }
}
// 线上手写签名（1.7.0 签署确认面板）：文件/签署人/签署身份/意见 + 手写区 + 本人再次验证 + 确认签署；签名图哈希入链、原件存依据库
function signPad(opts) {
  opts = opts || {};
  return new Promise(resolve => {
    $('modalTitle').textContent = '请确认并签署文件';
    $('modalBody').innerHTML = `<div class="card">
    <p><b>文件：</b>${esc(opts.doc || '未命名文件')}</p>
    <p><b>签署人：</b>${esc(ME.userId)}</p>
    <p><b>签署身份：</b>${esc(ROLE_CN[ME.role] || ME.role)}</p>
    <p><b>表决意见：</b>${esc(opts.opinion || '确认')}</p>
    <p class="hint">请在下方区域手写签名（手指/触控笔/鼠标）。签署完成后，系统将签名与该用户、签署身份、文件版本及签署时间关联起来。</p>
    <canvas id="sigCanvas" width="560" height="180" style="border:1px solid var(--line);background:#fff;touch-action:none;max-width:100%"></canvas>
    <div class="row"><button class="ghost" onclick="sigClear()">清除后重新签署</button></div>
    <p class="hint">签署前需要本人再次验证身份</p>
    <div class="row"><input id="sigPwd" type="password" placeholder="登录密码（本人再次验证）"><button onclick="sigDone()">确认签署</button><button class="ghost" onclick="sigBio()">本地生物(Passkey)签署</button><button class="ghost" onclick="sigSkip()">跳过签名</button></div>
    <p id="sigMsg" class="msg"></p></div>`;
    $('modal').style.display = 'flex';
    const cv = $('sigCanvas'); const ctx = cv.getContext('2d'); ctx.lineWidth = 2.5; ctx.lineCap = 'round'; ctx.strokeStyle = '#111';
    let drawing = false, used = false;
    const pos = e => { const r = cv.getBoundingClientRect(); const t = e.touches ? e.touches[0] : e; return [(t.clientX - r.left) * (cv.width / r.width), (t.clientY - r.top) * (cv.height / r.height)]; };
    const down = e => { drawing = true; used = true; const [x, y] = pos(e); ctx.beginPath(); ctx.moveTo(x, y); e.preventDefault(); };
    const move = e => { if (!drawing) return; const [x, y] = pos(e); ctx.lineTo(x, y); ctx.stroke(); e.preventDefault(); };
    const up = () => { drawing = false; };
    cv.addEventListener('mousedown', down); cv.addEventListener('mousemove', move); window.addEventListener('mouseup', up);
    cv.addEventListener('touchstart', down); cv.addEventListener('touchmove', move); cv.addEventListener('touchend', up);
    window.sigClear = () => { ctx.clearRect(0, 0, cv.width, cv.height); used = false; };
    window.sigSkip = () => { closeModal(); resolve(null); };
    window.sigBio = async () => {
      try {
        const o = await api('/api/passkey/auth-options');
        const cred = await navigator.credentials.get({ publicKey: { challenge: WebAuthnB64ToBuf(o.publicKey.challenge), rpId: o.publicKey.rpId, allowCredentials: o.publicKey.allowCredentials.map(c => ({ type: 'public-key', id: WebAuthnB64ToBuf(c.id) })), userVerification: 'required', timeout: 60000 } });
        const r = cred.response;
        closeModal(); resolve({ method: 'LocalBio', bio: { credentialId: cred.id, authenticatorData: bufToB64url(r.authenticatorData), clientDataJSON: bufToB64url(r.clientDataJSON), signature: bufToB64url(r.signature), challengeKey: o.challengeKey } });
      } catch (e) { $('sigMsg').className = 'msg err'; $('sigMsg').textContent = '本地生物签署失败：' + e.message; }
    };
    window.sigDone = async () => {
      if (!used) { $('sigMsg').className = 'msg err'; $('sigMsg').textContent = '请先手写签名'; return; }
      try { await api('/api/session/verify', 'POST', { password: $('sigPwd').value }); }
      catch (e) { $('sigMsg').className = 'msg err'; $('sigMsg').textContent = e.message; return; }
      const blob = await new Promise(r2 => cv.toBlob(r2, 'image/png'));
      const fd = new FormData(); fd.append('file', blob, 'signature.png');
      const r = await fetch('/api/evidence', { method: 'POST', headers: { 'Authorization': 'Bearer ' + TOKEN }, body: fd });
      const j = await r.json(); if (!r.ok) { $('sigMsg').className = 'msg err'; $('sigMsg').textContent = j.error; return; }
      closeModal(); resolve({ name: '线上手写签名', hash: j.hash });
    };
  });
}
// 事件表格模板（操作员设计→线上决议通过→启用）
async function templatePanel() {
  const ts = await api('/api/form-templates');
  let h = `<div class="panel"><h3>事件表格模板（操作员设计 · 线上决议通过方可启用）</h3>
  <p class="hint">重大事件一律线上通过/驳回决议自动录入；需附表格的事件使用已启用模板采集字段。模板由操作员设计提交后自动发起股东会议案，表决通过后操作员启用。</p>`;
  if (ME.role === 'Operator') h += `<div class="card"><h4>设计新模板</h4><div class="grid2">
    <div><label>模板名称</label><input id="ftName" placeholder="如：采购验收单"></div>
    <div><label>适用事件类型</label><select id="ftType">${Object.keys(TEMPLATES).map(t => `<option value="${t}">${EVENT_CN[t] || t}</option>`).join('')}</select></div></div>
    <div id="ftFields"></div><button class="ghost" onclick="ftAddField()">＋ 增加字段</button>
    <div class="row"><input type="file" id="ftFile"><span class="hint">设计稿依据</span></div>
    <button onclick="ftSubmit()">提交模板并发起决议</button><p id="ftMsg" class="msg"></p></div>`;
  h += (ts.length ? table([['template_id', '模板'], ['name', '名称'], ['event_type', '适用事件'], ['status', '状态'], ['resolution_no', '决议'], ['op', '操作']], ts,
    { status: v => tag(v, { Pending: 'warn', Active: 'ok', Rejected: 'dim' }), op: (v, r) => ME.role === 'Operator' && r.status === 'Pending' ? `<button class="ghost" onclick="ftReview('${esc(r.template_id)}','${esc(r.resolution_no)}',true,'${esc(r.name)}','${esc(r.event_type)}')">决议通过后启用</button><button class="ghost" onclick="ftReview('${esc(r.template_id)}','${esc(r.resolution_no)}',false,'${esc(r.name)}','${esc(r.event_type)}')">驳回</button>` : '' })
    : '<p class="hint">暂无模板。</p>') + '</div>';
  return h;
}
function ftAddField() {
  $('ftFields').insertAdjacentHTML('beforeend', `<div class="row ftrow"><input class="ftk" placeholder="字段标识(英文)" style="width:140px"><input class="ftl" placeholder="中文标签" style="flex:1"><select class="ftt"><option value="str">文本</option><option value="num">数字</option></select><button class="ghost" onclick="this.parentNode.remove()">删</button></div>`);
}
async function ftSubmit() {
  try {
    const fields = [...document.querySelectorAll('#ftFields .ftrow')].map(r => ({ key: r.querySelector('.ftk').value.trim(), label: r.querySelector('.ftl').value.trim(), type: r.querySelector('.ftt').value })).filter(f => f.key && f.label);
    if (!fields.length) throw new Error('至少设计一个字段');
    const f = $('ftFile').files[0]; if (!f) throw new Error('须上传设计稿依据');
    const fd = new FormData(); fd.append('file', f);
    const r = await fetch('/api/evidence', { method: 'POST', headers: { 'Authorization': 'Bearer ' + TOKEN }, body: fd });
    const ej = await r.json(); if (!r.ok) throw new Error(ej.error);
    const j = await api('/api/form-template/submit', 'POST', { payload: { name: $('ftName').value, eventType: $('ftType').value, fields }, evidence: [{ name: ej.fileName, hash: ej.hash }] });
    $('ftMsg').className = 'msg ok'; $('ftMsg').textContent = `模板 ${j.templateId} 已提交，议案 ${j.resolutionNo} 进入线上表决`;
    openTab('res');
  } catch (e) { $('ftMsg').className = 'msg err'; $('ftMsg').textContent = e.message; }
}
async function ftReview(tid, rno, approve, name, et) {
  try {
    const h = await fileHash(new File(['模板决议执行说明 · ' + tid + ' · ' + rno + ' · ' + (approve ? '启用' : '驳回')], '模板决议执行说明.txt'));
    await api('/api/form-template/review', 'POST', { templateId: tid, resolutionNo: rno, approve, name, eventType: et, evidence: [{ name: '模板决议执行依据', hash: h }] });
    openTab('res');
  } catch (e) { alert(e.message); }
}
async function loadEvTemplates() {
  try {
    const ts = await api('/api/form-templates');
    const act = ts.filter(t => t.status === 'Active' && t.event_type === $('evType').value);
    window._EV_TPL = act;
    const box = document.createElement('div'); box.className = 'card';
    box.innerHTML = act.length ? `<h4>事件表格模板（决议通过方可使用）</h4><select id="evTpl" onchange="renderEvTpl()"><option value="">不使用模板</option>${act.map(t => `<option value="${t.template_id}">${esc(t.name)}</option>`).join('')}</select><div id="evTplFields"></div>` : '<p class="hint">本事件类型暂无已启用表格模板。</p>';
    $('evFields').appendChild(box);
  } catch (e) { }
}
function renderEvTpl() {
  const t = (window._EV_TPL || []).find(x => x.template_id === $('evTpl').value);
  const fs = t ? (typeof t.fields === 'string' ? JSON.parse(t.fields) : t.fields) : [];
  $('evTplFields').innerHTML = fs.map(f => `<div class="row"><b style="min-width:110px">${esc(f.label)}</b><input data-p="templateFields.${esc(f.key)}" data-t="${f.type === 'num' ? 'num' : 'str'}" style="flex:1"></div>`).join('');
}
// ---------- 1.7.0 印章与电子签章管理 + 统一签署体系 ----------
const SIGN_MATRIX = [
  ['普通内部确认', '账号验证＋操作确认（操作密码二次认证）', '已实现'],
  ['手机手写签名', '手指或触控笔书写，签署确认面板＋本人再次验证', '已实现'],
  ['数字指印', '屏幕按压标记（符号性标记，非指纹纹路）或指印图像采集/上传（单独同意）', '已实现'],
  ['真实纸面手印', '纸面按印后拍照或扫描归档', '已实现'],
  ['手机指纹验证', '调用设备本地生物识别认证（WebAuthn/Passkey，仅存公钥）', '已实现'],
  ['正式电子签名', '可靠电子签名及认证服务（第三方CA接口预留＋证书留痕）', '服务预留'],
  ['公司电子盖章', '合规电子印章服务（印章登记/证书/授权/使用审批/盖章留痕；第三方合规服务接口预留）', '流程已实现·合规服务预留'],
  ['多人联合签署', '每人独立登录、独立签署和留痕（决议逐人表决＋签署档案）', '已实现']
];
async function renderSeals() {
  const ss = await api('/api/seals');
  const us = await api('/api/seal/usages');
  const my = await api('/api/signs');
  const pks = await api('/api/passkeys');
  const sd = await api('/api/signed-docs');
  const isOp = ME.role === 'Operator';
  let h = `<h2>印章与电子签章管理（统一签署体系）</h2>
  <div class="panel"><h3>两条技术路线</h3>
  <p class="hint"><b>路线一·系统内部确认与签署</b>：一般内部事项、日常确认、普通业务文件及非重大事项。支持手机屏幕手写签名、屏幕数字指印标记、纸面指印照片/扫描上传、账号登录＋二次身份验证；记录文件版本、签署人、签署身份、时间与操作，并与对应业务事件关联。</p>
  <p class="hint"><b>路线二·正式法律文件的可靠电子签署</b>：股东会/董事会/监事会决议、正式合同、股权转让、重大授权等。支持可靠电子签名、手机手写签名、按手印图像/采集附件（补充签署材料）、公司依法制作和授权使用的电子印章；电子签名认证及文件完整性校验、签署时间/身份/文件哈希/验证记录、多人依次或同时签署、签署后文件锁定和版本留存。正式文件建议接入依法设立的电子认证服务及合规电子签章服务；符合《电子签名法》第十三条条件的可靠电子签名与手写签名或者盖章具有同等法律效力。《民法典》第四百九十条：合同书形式订立合同，当事人签名、盖章或者按指印均可作为合同成立方式。</p>
  <p class="hint"><b>技术区分（重要）</b>：手机屏幕手写签名、留下指印图像、手机指纹识别是三种不同技术。普通手机触摸屏不能直接读取指纹纹路，手指在屏幕滑动只形成手写轨迹，并非真正指纹图像；屏幕"数字指印标记"为符号性按压标记。如需真实指印，请纸面按印后拍照上传，或使用适配的指纹采集设备。</p></div>
  <p class="hint">电子印章不是上传一张红色公章图片随意贴到PDF：本系统印章须登记申请及制作资料、证书与有效期、授权人员、使用范围与限制，启用与撤销经线上决议，每次盖章凭使用审批决议留痕并可查验。<b>具备法律效力的可靠电子签名/合规电子印章须接入依法设立的第三方认证/印章服务（接口预留）；当前系统提供哈希链存证、证书留痕与签署档案，属存证级而非替代合规服务。</b></p>
  <p class="hint">签署模式明示：事件层签名为<b>托管代签</b>（服务端密钥代签，生产应接 CA/硬件密钥）；手写/Passkey 断言/指印为<b>本人签署意愿证据</b>（Passkey 断言已入链、验真可离线复验）；对外具司法效力的签署须接入 e签宝/法大大/契约锁（适配层预留，当前未接入）。</p>
  <p class="hint"><b>生物识别隐私：</b>指纹/面容属敏感个人信息。手机指纹验证优先使用操作系统本地生物识别或 Passkey，生物特征全程留在设备安全区，系统仅存公钥与断言验签结果，不收集/不保存原始指纹模板。确需采集指印图像的，须明确告知用途并取得单独同意（签署时勾选），图像哈希入链、原件受限访问。</p>
  <div class="panel"><h3>签署类型对应表</h3>${table([['t', '签署类型'], ['w', 'EquiLedger 实现方式'], ['s', '状态']], SIGN_MATRIX.map(r => ({ t: r[0], w: r[1], s: r[2] })), { s: v => tag(v, { '已实现': 'ok', '服务预留': 'warn', '流程已实现·合规服务预留': 'warn' }) })}</div>
  <div class="panel"><h3>印章登记簿</h3>${ss.length ? table([['seal_id', '印章号'], ['name', '名称'], ['kind', '类别'], ['status', '状态'], ['cert_issuer', '证书机构'], ['cert_serial', '证书序列号'], ['valid', '有效期'], ['au', '授权人员'], ['scope', '使用范围/限制'], ['op', '操作']], ss.map(s => ({ ...s, valid: (s.cert_valid_from || '') + ' ~ ' + (s.cert_valid_to || ''), au: (typeof s.authorized_users === 'string' ? JSON.parse(s.authorized_users || '[]') : s.authorized_users || []).join('、'), scope: (s.scope || '') + ' / ' + (s.restrictions || '') })),
    { kind: v => SEAL_KIND_CN[v] || v, status: v => tag(v, { Pending: 'warn', Active: 'ok', Suspended: 'warn', Revoked: 'dim' }), op: (v, r) => isOp ? (r.status === 'Pending' ? `<button class="ghost" onclick="sealActivate('${esc(r.seal_id)}','${esc(r.resolution_no)}','${esc(r.name)}','${esc(r.kind)}')">决议通过后启用</button>` : '') + (r.status === 'Active' ? `<button class="ghost" onclick="sealSuspend('${esc(r.seal_id)}')">停用</button><button class="ghost" onclick="sealRevokePropose('${esc(r.seal_id)}','${esc(r.name)}','${esc(r.kind)}')">发起撤销决议</button>` : '') + (r.status === 'Suspended' ? `<button class="ghost" onclick="sealRevokePropose('${esc(r.seal_id)}','${esc(r.name)}','${esc(r.kind)}')">发起撤销决议</button>` : '') : '' }) : '<p class="hint">暂无印章登记。</p>'}</div>`;
  if (isOp) h += `<div class="card"><h4>印章登记申请（自动发起股东会决议·通过方可启用）</h4><div class="grid2">
    <div><label>印章名称</label><input id="slName" placeholder="如：XX公司合同专用章"></div>
    <div><label>类别</label><select id="slKind">${Object.keys(SEAL_KIND_CN).map(k => `<option value="${k}">${SEAL_KIND_CN[k]}</option>`).join('')}</select></div>
    <div><label>证书颁发机构</label><input id="slIssuer" placeholder="依法设立的电子认证服务机构"></div>
    <div><label>证书序列号</label><input id="slSerial"></div>
    <div><label>证书有效期起</label><input id="slVf" type="date"></div>
    <div><label>证书有效期止</label><input id="slVt" type="date"></div>
    <div><label>使用范围</label><input id="slScope" placeholder="如：仅限本公司合同签署"></div>
    <div><label>使用限制</label><input id="slRestr" placeholder="如：单笔金额上限/禁止对外担保"></div>
    <div><label>授权人员（用户名逗号分隔）</label><input id="slAu" placeholder="op,zhang"></div>
    <div><label>印模图像（仅留痕）</label><input type="file" id="slImg" accept="image/*"></div>
    <div><label>证书文件</label><input type="file" id="slCert"></div>
    <div><label>申请及制作资料</label><input type="file" id="slDoc"></div></div>
    <button onclick="sealRegister()">提交登记并发起决议</button><p id="slMsg" class="msg"></p></div>
  <div class="card"><h4>印章使用审批与盖章（授权人员）</h4><div class="grid2">
    <div><label>印章</label><select id="suSeal">${ss.filter(s => s.status === 'Active').map(s => `<option value="${esc(s.seal_id)}">${esc(s.name)}</option>`).join('')}</select></div>
    <div><label>文件编号</label><input id="suRef" placeholder="如：CT-2026-001"></div>
    <div><label>文件版本</label><input id="suVer" placeholder="如：v1"></div>
    <div><label>用印用途</label><input id="suPurpose"></div>
    <div><label>待盖章文件（哈希入链）</label><input type="file" id="suDoc"></div>
    <div><label>使用审批决议号（通过后）</label><input id="suRes" placeholder="RES-…"></div></div>
    <div class="row"><button class="ghost" onclick="sealUsePropose()">发起使用审批决议</button><button onclick="sealStamp()">凭决议盖章留痕</button></div><p id="suMsg" class="msg"></p></div>`;
  h += `<div class="panel"><h3>电子盖章记录</h3>${us.length ? table([['usage_id', '盖章号'], ['seal_id', '印章'], ['doc_ref', '文件'], ['doc_hash', '文件哈希'], ['user_id', '盖章人'], ['approval_resolution_no', '审批决议'], ['cert_serial', '证书序列号'], ['created_at', '时间']], us) : '<p class="hint">暂无盖章记录。</p>'}</div>
  <div class="panel"><h3>统一签署（本人独立签署留痕）</h3><div class="grid2">
    <div><label>签署路线</label><select id="sgRoute" onchange="sgMethodHint()"><option value="Internal">路线一·内部确认签署</option><option value="Formal">路线二·正式法律文件签署</option></select></div>
    <div><label>文件类型</label><select id="sgType"><option value="Contract">合同</option><option value="Resolution">决议</option><option value="ShareTransfer">股权转让</option><option value="MajorAuth">重大授权</option><option value="Archive">档案</option><option value="Other">其他文件</option></select></div>
    <div><label>文件编号</label><input id="sgRef"></div>
    <div><label>文件版本</label><input id="sgVer" placeholder="如：v1"></div>
    <div><label>签署方式</label><select id="sgMethod" onchange="sgMethodHint()">${Object.keys(SIGN_METHOD_CN).filter(m => m !== 'CompanySeal').map(m => `<option value="${m}">${SIGN_METHOD_CN[m]}</option>`).join('')}</select></div>
    <div><label>待签署文件（哈希=文件版本锚）</label><input type="file" id="sgDoc"></div>
    <div><label>指印/手印图像（数字指印/纸面手印）</label><input type="file" id="sgPrint" accept="image/*"></div>
    <div><label>认证服务证书参考（正式电子签名）</label><input id="sgCert" placeholder="第三方CA证书序列号"></div>
    <div><label>操作密码（普通内部确认）</label><input id="sgOp" type="password"></div></div>
    <p id="sgConsentBox" class="hint" style="display:none"><label><input type="checkbox" id="sgConsent"> 我已被告知：指印图像/标记属生物识别敏感个人信息相关采集，仅用于本次签署留痕与查验，哈希入链、原件受限访问；我单独同意采集。</label></p>
    <p class="hint" id="sgHint"></p>
    <div class="row"><button onclick="sgSubmit()">签署并留痕</button><button class="ghost" onclick="pkRegister()">登记本机Passkey</button><button class="ghost" onclick="sgLocalBio()">Passkey本地生物验证签署</button></div>
    <p id="sgMsg" class="msg"></p>
    <p class="hint">我的Passkey：${pks.length ? pks.map(p => esc(p.credential_id.slice(0, 12)) + '… <button class="ghost" onclick="pkRemove(\'' + esc(p.credential_id) + '\')">移除</button>').join(' ') : '未登记（登记后可以用系统指纹/面容完成本人验证签署）'}</p></div>
  <div class="panel"><h3>签署后文件锁定与版本留存（正式路线）</h3>${sd.length ? table([['doc_ref', '文件'], ['doc_version', '版本'], ['doc_hash', '文件哈希'], ['locked', '锁定'], ['locked_at', '首签锁定时间']], sd, { locked: v => v ? tag('已锁定', { '已锁定': 'ok' }) : tag('未锁定', { '未锁定': 'warn' }) }) : '<p class="hint">暂无锁定文件：正式路线签署后自动锁定该版本，多人依次/同时签署须同一文件哈希。</p>'}</div>
  <div class="panel"><h3>签章验证及历史文件查验</h3><div class="row"><input id="svHash" placeholder="输入签名哈希或文件哈希" style="flex:1"><button onclick="signVerify()">查验</button></div><div id="svOut"></div></div>
  <div class="panel"><h3>我的签署档案</h3>${my.length ? table([['sign_id', '签署号'], ['doc_type', '文件类型'], ['doc_ref', '文件'], ['doc_version', '版本'], ['method', '签署方式'], ['role_at_sign', '签署身份'], ['opinion', '意见'], ['created_at', '签署时间']], my, { method: v => SIGN_METHOD_CN[v] || v, role_at_sign: v => ROLE_CN[v] || v || '—' }) : '<p class="hint">暂无签署记录。</p>'}</div>`;
  return h;
}
function sgMethodHint() {
  const m = $('sgMethod').value;
  $('sgConsentBox').style.display = (m === 'PrintImage' || m === 'PrintMark') ? 'block' : 'none';
  const formal = $('sgRoute').value === 'Formal';
  $('sgHint').textContent = m === 'ReliableESign' ? '正式电子签名：须先配置第三方签章服务（环境变量）；提交时系统自动向服务商换取签署流与存证号写入证书参考并入链；未配置或服务商不可达将拒绝提交。'
    : m === 'LocalBio' ? '请使用「Passkey本地生物验证签署」按钮：指纹/面容在设备本地完成，系统只验签断言。'
    : m === 'PrintMark' ? '屏幕按压为符号性指印标记：普通触摸屏不能读取指纹纹路。真实指印请选「真实纸面手印」拍照上传或使用适配指纹采集设备。'
    : m === 'CompanySeal' ? '公司电子盖章请走上方印章使用审批流程。'
    : formal ? '正式路线：须上传待签署文件取得哈希（完整性校验），签署后该版本自动锁定；多人依次/同时签署须同一文件哈希；建议接入依法设立的电子认证/合规签章服务。' : '';
}
// 屏幕数字指印标记：按压≥0.8秒生成符号性标记图（非指纹纹路），哈希入链
function markPad() {
  return new Promise(resolve => {
    $('modalTitle').textContent = '数字指印标记（屏幕按压·符号性标记）';
    $('modalBody').innerHTML = `<p class="hint">用手指/鼠标按住下方区域≥0.8秒完成按压标记。普通触摸屏不能读取指纹纹路，本标记为符号性留痕；真实指印请纸面按印后拍照上传。</p>
    <div id="mkPad" style="height:160px;border:1px dashed var(--line);background:#fff;display:flex;align-items:center;justify-content:center;touch-action:none;user-select:none"><span class="hint">在此处按压</span></div>
    <div class="row"><button onclick="mkDone()">完成标记并上传</button><button class="ghost" onclick="mkSkip()">取消</button></div><p id="mkMsg" class="msg"></p>`;
    $('modal').style.display = 'flex';
    let t0 = 0, ms = 0;
    const pad = $('mkPad');
    const down = e => { t0 = Date.now(); pad.style.background = '#fde8e8'; e.preventDefault(); };
    const up = () => { if (t0) { ms = Date.now() - t0; t0 = 0; pad.style.background = '#fff'; pad.innerHTML = '<span class="hint">按压 ' + ms + ' ms（≥800ms 有效）</span>'; } };
    pad.addEventListener('mousedown', down); pad.addEventListener('touchstart', down);
    window.addEventListener('mouseup', up); pad.addEventListener('touchend', up);
    window.mkSkip = () => { closeModal(); resolve(null); };
    window.mkDone = async () => {
      if (ms < 800) { $('mkMsg').className = 'msg err'; $('mkMsg').textContent = '按压不足0.8秒：请重新按压'; return; }
      const cv = document.createElement('canvas'); cv.width = 400; cv.height = 200;
      const ctx = cv.getContext('2d');
      ctx.fillStyle = '#fff'; ctx.fillRect(0, 0, 400, 200);
      ctx.strokeStyle = '#b00'; ctx.lineWidth = 2;
      for (let i = 1; i <= 5; i++) { ctx.beginPath(); ctx.ellipse(200, 90, 18 * i, 24 * i, 0, 0, Math.PI * 2); ctx.stroke(); }
      ctx.fillStyle = '#333'; ctx.font = '12px sans-serif';
      ctx.fillText('数字指印标记（符号性·非指纹纹路） 按压' + ms + 'ms ' + new Date().toISOString(), 20, 185);
      const blob = await new Promise(r2 => cv.toBlob(r2, 'image/png'));
      const fd = new FormData(); fd.append('file', blob, 'printmark.png');
      const r = await fetch('/api/evidence', { method: 'POST', headers: { 'Authorization': 'Bearer ' + TOKEN }, body: fd });
      const j = await r.json(); if (!r.ok) { $('mkMsg').className = 'msg err'; $('mkMsg').textContent = j.error; return; }
      closeModal(); resolve({ name: '数字指印标记', hash: j.hash });
    };
  });
}
async function upEv(inp, name) {
  const f = $(inp).files[0]; if (!f) return null;
  const fd = new FormData(); fd.append('file', f);
  const r = await fetch('/api/evidence', { method: 'POST', headers: { 'Authorization': 'Bearer ' + TOKEN }, body: fd });
  const j = await r.json(); if (!r.ok) throw new Error(j.error);
  return { name: name || j.fileName, hash: j.hash };
}
async function sealRegister() {
  try {
    const img = await upEv('slImg', '印模图像'), cert = await upEv('slCert', '电子印章证书'), doc = await upEv('slDoc', '印章申请及制作资料');
    if (!doc) throw new Error('须上传申请及制作资料');
    const payload = {
      name: $('slName').value, kind: $('slKind').value, imageHash: img?.hash || '', certIssuer: $('slIssuer').value, certSerial: $('slSerial').value,
      certValidFrom: $('slVf').value, certValidTo: $('slVt').value, certHash: cert?.hash || '', scope: $('slScope').value, restrictions: $('slRestr').value,
      authorizedUsers: $('slAu').value.split(/[,，]/).map(s => s.trim()).filter(Boolean)
    };
    const j = await api('/api/seal/register', 'POST', { payload, evidence: [img, cert, doc].filter(Boolean) });
    $('slMsg').className = 'msg ok'; $('slMsg').textContent = `印章 ${j.sealId} 登记入链，议案 ${j.resolutionNo} 进入线上表决（赞成须手写签名）`;
    openTab('seals');
  } catch (e) { $('slMsg').className = 'msg err'; $('slMsg').textContent = e.message; }
}
async function sealActivate(sid, rno, name, kind) {
  try {
    const h = await fileHash(new File(['印章启用执行说明 · ' + sid], '印章启用说明.txt'));
    await api('/api/seal/activate', 'POST', { sealId: sid, resolutionNo: rno, name, kind, evidence: [{ name: '印章决议执行依据', hash: h }] });
    openTab('seals');
  } catch (e) { alert(e.message); }
}
async function sealSuspend(sid) {
  const reason = prompt('停用原因（风控处置留痕）：'); if (!reason) return;
  try {
    const h = await fileHash(new File(['印章停用风控说明 · ' + sid + ' · ' + reason], '印章停用说明.txt'));
    await api('/api/seal/suspend', 'POST', { payload: { sealId: sid, reason }, evidence: [{ name: '停用风控依据', hash: h }] });
    openTab('seals');
  } catch (e) { alert(e.message); }
}
async function sealRevokePropose(sid, name, kind) {
  const reason = prompt('撤销原因（将发起股东会决议）：'); if (!reason) return;
  try {
    const no = 'RES-SLRV-' + Date.now().toString(36).toUpperCase();
    const h = await fileHash(new File(['印章撤销议案 · ' + sid + ' · ' + reason], '撤销议案.txt'));
    await api('/api/events', 'POST', { type: 'ResolutionProposed', payload: { resolutionNo: no, title: '电子印章撤销：' + name, kind: 'Seal', body: 'Shareholders', params: { sealId: sid, name, kind } }, evidence: [{ name: '撤销议案依据', hash: h }] });
    const rno = prompt('议案已发起：' + no + '。表决通过后输入决议号执行撤销（可稍后在决议页查看）：', no);
    if (!rno) return;
    const h2 = await fileHash(new File(['印章撤销执行说明 · ' + sid], '撤销执行说明.txt'));
    await api('/api/seal/revoke', 'POST', { sealId: sid, resolutionNo: rno, name, kind, reason, evidence: [{ name: '撤销决议执行依据', hash: h2 }] });
    openTab('seals');
  } catch (e) { alert(e.message); }
}
async function sealUsePropose() {
  try {
    const doc = await upEv('suDoc', '待盖章文件'); if (!doc) throw new Error('须上传待盖章文件');
    const no = 'RES-SU-' + Date.now().toString(36).toUpperCase();
    const payload = { sealId: $('suSeal').value, docRef: $('suRef').value, docHash: doc.hash, docVersion: $('suVer').value, purpose: $('suPurpose').value };
    window._SEAL_USE = { ...payload, rno: no };
    await api('/api/events', 'POST', { type: 'ResolutionProposed', payload: { resolutionNo: no, title: '印章使用审批：' + payload.docRef, kind: 'SealUse', body: 'Shareholders', params: { sealId: payload.sealId, docHash: payload.docHash, docRef: payload.docRef } }, evidence: [doc] });
    $('suRes').value = no;
    $('suMsg').className = 'msg ok'; $('suMsg').textContent = '使用审批议案 ' + no + ' 已发起：表决通过后凭决议盖章。';
  } catch (e) { $('suMsg').className = 'msg err'; $('suMsg').textContent = e.message; }
}
async function sealStamp() {
  try {
    const u = window._SEAL_USE; if (!u) throw new Error('请先发起使用审批决议');
    const rno = $('suRes').value; if (rno !== u.rno) throw new Error('决议号与本次审批不符');
    const j = await api('/api/seal/stamp', 'POST', { resolutionNo: rno, payload: { sealId: u.sealId, docRef: u.docRef, docHash: u.docHash, docVersion: u.docVersion, purpose: u.purpose }, evidence: [{ name: '待盖章文件', hash: u.docHash }] });
    $('suMsg').className = 'msg ok'; $('suMsg').textContent = '盖章留痕 ' + j.usageId + '：记录与证书序列号关联，可查验。';
    window._SEAL_USE = null; openTab('seals');
  } catch (e) { $('suMsg').className = 'msg err'; $('suMsg').textContent = e.message; }
}
async function sgSubmit() {
  try {
    const m = $('sgMethod').value;
    const doc = await upEv('sgDoc', '待签署文件');
    const payload = { docType: $('sgType').value, docRef: $('sgRef').value, docVersion: $('sgVer').value || (doc ? doc.hash.slice(0, 12) : ''), docHash: doc?.hash || '', method: m, opinion: 'Approve', signatureHash: '', certRef: $('sgCert').value, consent: (m === 'PrintImage' || m === 'PrintMark') ? $('sgConsent').checked : false, route: $('sgRoute').value };
    let evidence = doc ? [doc] : [];
    if (m === 'Handwrite') {
      const sig = await signPad({ doc: payload.docType + ' ' + payload.docRef, opinion: '确认签署' });
      if (!sig) throw new Error('已跳过签名：手写签名方式不可跳过');
      payload.signatureHash = sig.hash; evidence.push(sig);
    } else if (m === 'PrintMark') {
      const mk = await markPad();
      if (!mk) throw new Error('已取消指印标记');
      payload.signatureHash = mk.hash; evidence.push(mk);
    } else if (m === 'PrintImage' || m === 'PaperPrint') {
      const pr = await upEv('sgPrint', m === 'PrintImage' ? '数字指印图像' : '纸面手印归档');
      if (!pr) throw new Error('须上传指印/手印图像');
      payload.signatureHash = pr.hash; evidence.push(pr);
    } else if (m === 'LocalBio') { throw new Error('请使用「Passkey本地生物验证签署」按钮'); }
    else if (m === 'ReliableESign') {
      const es = await api('/api/esign/sign', 'POST', { docRef: payload.docRef, docHash: payload.docHash, signer: ME.userId || '', options: { route: payload.route } });
      payload.certRef = 'esign:' + es.provider + ':' + es.flowId + ':' + es.evidence;
    }
    const j = await api('/api/sign', 'POST', { payload, evidence, opSecret: $('sgOp').value });
    $('sgMsg').className = 'msg ok'; $('sgMsg').textContent = '签署留痕 ' + j.signId + '：签名与用户/身份/文件版本/时间关联入链。';
    openTab('seals');
  } catch (e) { $('sgMsg').className = 'msg err'; $('sgMsg').textContent = e.message; }
}
async function signVerify() {
  const h = $('svHash').value.trim(); if (!h) return;
  try {
    const j = await api('/api/sign/verify?hash=' + encodeURIComponent(h));
    $('svOut').innerHTML = j.ok ? table([['sign_id', '签署号'], ['user_id', '签署人'], ['role_at_sign', '签署身份'], ['doc_type', '文件类型'], ['doc_ref', '文件'], ['doc_version', '版本'], ['method', '方式'], ['opinion', '意见'], ['created_at', '时间']], j.records, { method: v => SIGN_METHOD_CN[v] || v, role_at_sign: v => ROLE_CN[v] || v || '—' }) : '<p class="msg err">未查验到对应签署记录：哈希不符或文件未被签署。</p>';
  } catch (e) { $('svOut').innerHTML = '<p class="msg err">' + esc(e.message) + '</p>'; }
}
// ---- Passkey：设备本地生物识别，系统仅存公钥 ----
async function pkRegister() {
  try {
    if (!window.PublicKeyCredential) throw new Error('本设备/浏览器不支持 WebAuthn');
    const o = await api('/api/passkey/register-options');
    const opt = o.publicKey;
    opt.challenge = WebAuthnB64ToBuf(opt.challenge); opt.user.id = WebAuthnB64ToBuf(opt.user.id);
    const cred = await navigator.credentials.create({ publicKey: opt });
    const j = await api('/api/passkey/register', 'POST', {
      challengeKey: o.challengeKey,
      clientDataJSON: bufToB64url(new Uint8Array(cred.response.clientDataJSON)),
      attestationObject: bufToB64url(new Uint8Array(cred.response.attestationObject))
    });
    alert('Passkey 登记成功：' + j.credentialId.slice(0, 12) + '…（仅存公钥，生物特征留在设备本地）');
    openTab('seals');
  } catch (e) { alert(e.message || e); }
}
async function pkRemove(cid) {
  try { await api('/api/passkey/remove', 'POST', { credentialId: cid }); openTab('seals'); } catch (e) { alert(e.message); }
}
async function sgLocalBio() {
  try {
    if (!window.PublicKeyCredential) throw new Error('本设备/浏览器不支持 WebAuthn');
    const doc = await upEv('sgDoc', '待签署文件');
    const o = await api('/api/passkey/auth-options');
    const opt = o.publicKey;
    opt.challenge = WebAuthnB64ToBuf(opt.challenge);
    opt.allowCredentials = (opt.allowCredentials || []).map(c => ({ type: c.type, id: WebAuthnB64ToBuf(c.id) }));
    const as = await navigator.credentials.get({ publicKey: opt });
    const j = await api('/api/sign/localbio', 'POST', {
      challengeKey: o.challengeKey,
      credentialId: bufToB64url(new Uint8Array(as.rawId)),
      authenticatorData: bufToB64url(new Uint8Array(as.response.authenticatorData)),
      clientDataJSON: bufToB64url(new Uint8Array(as.response.clientDataJSON)),
      signature: bufToB64url(new Uint8Array(as.response.signature)),
      payload: { docType: $('sgType').value, docRef: $('sgRef').value, docVersion: $('sgVer').value || (doc ? doc.hash.slice(0, 12) : ''), docHash: doc?.hash || '', opinion: 'Approve', signatureHash: doc?.hash || '' },
      evidence: doc ? [doc] : []
    });
    $('sgMsg').className = 'msg ok'; $('sgMsg').textContent = '本地生物验证签署留痕 ' + j.signId + '（设备本地指纹/面容完成本人验证，系统仅验签断言）。';
    openTab('seals');
  } catch (e) { $('sgMsg').className = 'msg err'; $('sgMsg').textContent = e.message || String(e); }
}
function WebAuthnB64ToBuf(s) { s = s.replace(/-/g, '+').replace(/_/g, '/'); while (s.length % 4) s += '='; const b = atob(s); const u = new Uint8Array(b.length); for (let i = 0; i < b.length; i++) u[i] = b.charCodeAt(i); return u.buffer; }
function bufToB64url(u) { let s = ''; for (let i = 0; i < u.length; i++) s += String.fromCharCode(u[i]); return btoa(s).replace(/=/g, '').replace(/\+/g, '-').replace(/\//g, '_'); }