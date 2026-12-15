// 玄铁栈道 EquiLedger · 公司设立向导（仅未设立时下发；设立后服务端对本文件永久404，代码不存在、不可被开发者工具分析）
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
(function () {
  const SOLO = new Set(['一人有限责任公司', '个人独资企业', '个体工商户']);
  const WROLES = [['Operator', '授权操作员'], ['Supervisor', '监事'], ['Chairman', '董事长'], ['Director', '董事'], ['Shareholder', '股东'], ['Admin', 'IT管理员'], ['Employee', '员工']];
  let MEMBERS = [], WLS = [];
  const PRESETS = {
    'llc-multi': { name: '玄铁栈道科技有限责任公司', type: '有限责任公司', cap: 1000000, tags: '软件',
      members: [['Operator', 'op', 'Op#12345'], ['Shareholder', 'alice', 'A#12345', 600000], ['Shareholder', 'bob', 'B#12345', 400000], ['Supervisor', 'sup', 'S#12345'], ['Admin', 'adm', 'Ad#12345']], wl: [['6222000011112222', '供应商A']] },
    'llc-solo': { name: '玄铁栈道科技有限责任公司', type: '一人有限责任公司', cap: 1000000, tags: '软件',
      members: [['Operator', 'op', 'Op#12345', 1000000], ['Supervisor', 'sup', 'S#12345']], wl: [] },
    'joint': { name: '玄铁栈道科技股份有限公司', type: '股份有限公司', cap: 5000000, tags: '软件',
      members: [['Operator', 'op', 'Op#12345'], ['Shareholder', 'alice', 'A#12345', 3000000], ['Shareholder', 'bob', 'B#12345', 2000000], ['Supervisor', 'sup', 'S#12345'], ['Admin', 'adm', 'Ad#12345']], wl: [['6222000011112222', '供应商A']] },
    'sole': { name: '玄铁栈道科技中心', type: '个人独资企业', cap: 1000000, tags: '软件',
      members: [['Operator', 'op', 'Op#12345', 1000000], ['Supervisor', 'sup', 'S#12345']], wl: [] },
    'partner': { name: '玄铁栈道科技合伙企业（普通合伙）', type: '合伙企业', cap: 1000000, tags: '软件',
      members: [['Operator', 'op', 'Op#12345'], ['Shareholder', 'alice', 'A#12345', 600000], ['Shareholder', 'bob', 'B#12345', 400000], ['Supervisor', 'sup', 'S#12345']], wl: [['6222000011112222', '供应商A']] },
    'individual': { name: '玄铁栈道经营部', type: '个体工商户', cap: 100000, tags: '零售',
      members: [['Operator', 'op', 'Op#12345', 100000], ['Supervisor', 'sup', 'S#12345']], wl: [] },
    'foreign': { name: '玄铁栈道科技（外商投资）有限责任公司', type: '外商投资企业', cap: 1000000, tags: '软件',
      members: [['Operator', 'op', 'Op#12345'], ['Shareholder', 'alice', 'A#12345', 600000], ['Shareholder', 'bob', 'B#12345', 400000], ['Supervisor', 'sup', 'S#12345'], ['Admin', 'adm', 'Ad#12345']], wl: [['6222000011112222', '供应商A']] },
    'branch': { name: '玄铁栈道科技有限责任公司南阳分公司', type: '分支机构', cap: 0, tags: '软件',
      members: [['Operator', 'op', 'Op#12345'], ['Supervisor', 'sup', 'S#12345']], wl: [] }
  };
  const EX_KINDS = {
    'Charter.Inheritance': { cn: '继承条款', f: [['mode', '处理方式', 'sel', { Inherit: '继承人继承', Buyout: '公司回购' }]] },
    'Charter.Voting': { cn: '表决规则', f: [['basis', '表决依据', 'sel', { Subscribed: '按认缴', PaidIn: '按实缴' }], ['threshold', '通过比例(0-1)', 'num']] },
    'Charter.ExitValuation': { cn: '退出估值', f: [['method', '估值方法', 'sel', { NetAsset: '净资产', Appraisal: '评估值' }], ['installments', '分期期数', 'num']] },
    'Charter.Dividend': { cn: '分红规则', f: [['payoutRatio', '分配比例(0-1)', 'num'], ['forceMinRatio', '强制最低比例', 'num']] },
    'RoutineAuth': { cn: '日常授权', f: [['singleLimit', '单笔限额', 'num'], ['monthlyCap', '月度上限', 'num']] },
    'Custom': { cn: '自定义(律师提供标识)', f: [] }
  };
  const isSolo = () => SOLO.has($('coType').value);
  function roleOptions(cur) {
    const list = isSolo() ? WROLES.filter(r => r[0] === 'Operator' || r[0] === 'Supervisor') : WROLES;
    return list.map(r => `<option value="${r[0]}" ${cur === r[0] ? 'selected' : ''}>${r[1]}</option>`).join('');
  }
  function addMember(m) {
    MEMBERS.push(m || { role: isSolo() ? 'Supervisor' : 'Shareholder', username: '', password: '', realName: '', idNumber: '', subscribed: '' });
    renderMembers();
  }
  function delMember(i) { MEMBERS.splice(i, 1); renderMembers(); }
  function renderMembers() {
    $('memberTable').querySelector('tbody').innerHTML = MEMBERS.map((m, i) => `<tr>
      <td><select onchange="MEMBERS[${i}].role=this.value">${roleOptions(m.role)}</select></td>
      <td><input value="${esc(m.username)}" oninput="MEMBERS[${i}].username=this.value" placeholder="登录名"></td>
      <td>${m.role === 'Operator' ? `<input type="password" value="${esc(m.password)}" oninput="MEMBERS[${i}].password=this.value" placeholder="登录密码(本人自设≥8位)"><input type="password" value="${esc(m.opSecret || '')}" oninput="MEMBERS[${i}].opSecret=this.value" placeholder="操作密码(本人自设≥8位)">` : '<span class="hint">本人经邀请链接自设</span>'}</td>
      <td><input value="${esc(m.realName)}" oninput="MEMBERS[${i}].realName=this.value" placeholder="身份证上的姓名"></td>
      <td><input value="${esc(m.idNumber)}" oninput="MEMBERS[${i}].idNumber=this.value" placeholder="18位身份证号" maxlength="18"></td>
      <td><input type="number" value="${esc(m.subscribed)}" oninput="MEMBERS[${i}].subscribed=this.value" placeholder="0"></td>
      <td><button class="ghost" onclick="delMember(${i})">移除</button></td></tr>`).join('');
    $('soloHint').style.display = isSolo() ? 'block' : 'none';
  }
  function addWl(w) { WLS.push(w || { accountNo: '', holder: '' }); renderWl(); }
  function delWl(i) { WLS.splice(i, 1); renderWl(); }
  function renderWl() {
    $('wlTable').querySelector('tbody').innerHTML = WLS.map((w, i) => `<tr>
      <td><input value="${esc(w.accountNo)}" oninput="WLS[${i}].accountNo=this.value" placeholder="银行账号"></td>
      <td><input value="${esc(w.holder)}" oninput="WLS[${i}].holder=this.value" placeholder="户名"></td>
      <td><button class="ghost" onclick="delWl(${i})">移除</button></td></tr>`).join('');
  }
  function loadPreset(skipConfirm) {
    if (!skipConfirm && !confirm('建议检查您公司营业执照上的全名，和您所勾选的企业类型。\n\n取消 = 不载入模板\n确定 = 载入模板（载入后请逐项修改为真实信息）')) return;
    const p = PRESETS[$('setupPreset').value] || PRESETS['llc-multi'];
    $('coName').value = p.name; $('coType').value = p.type; $('coCap').value = p.cap; $('coTags').value = p.tags;
    MEMBERS = p.members.map(m => ({ role: m[0], username: m[1], password: m[2], realName: '', idNumber: '', subscribed: m[3] ?? '' }));
    WLS = p.wl.map(w => ({ accountNo: w[0], holder: w[1] }));
    if (isSolo()) MEMBERS = MEMBERS.filter(m => m.role === 'Operator' || m.role === 'Supervisor');
    renderMembers(); renderWl();
  }
  function onTypeChange() {
    if (isSolo()) MEMBERS = MEMBERS.filter(m => m.role === 'Operator' || m.role === 'Supervisor');
    renderMembers();
  }
  function exFields(sel) {
    const box = sel.parentNode.querySelector('.exf'); const k = sel.value;
    if (k === 'Custom') { box.innerHTML = `<input class="exck" placeholder="条款标识(律师提供)" style="flex:1"><input class="expk" placeholder="参数名" style="flex:1"><input class="expv" placeholder="参数值" style="flex:1">`; return; }
    box.innerHTML = EX_KINDS[k].f.map(([key, label, t, opts]) => t === 'sel'
      ? `<select data-k="${key}" title="${label}">${Object.entries(opts).map(([a, b]) => `<option value="${a}">${b}</option>`).join('')}</select>`
      : `<input data-k="${key}" type="number" step="0.01" placeholder="${label}" style="width:140px">`).join('');
  }
  function addExRule() {
    $('exRules').insertAdjacentHTML('beforeend', `<div class="row exrule"><select class="exk" onchange="exFields(this)">${Object.entries(EX_KINDS).map(([k, v]) => `<option value="${k}">${v.cn}</option>`).join('')}</select><span class="exf row" style="flex:1"></span><button class="ghost" onclick="this.parentNode.remove()">删</button></div>`);
    exFields($('exRules').lastElementChild.querySelector('.exk'));
  }
  function collectExRules() {
    const out = [];
    document.querySelectorAll('#exRules .exrule').forEach(r => {
      const k = r.querySelector('.exk').value;
      if (k === 'Custom') {
        const ck = r.querySelector('.exck').value.trim(); if (!ck) return;
        const pk = r.querySelector('.expk').value.trim(), pv = r.querySelector('.expv').value.trim();
        const params = {}; if (pk) params[pk] = (pv !== '' && !isNaN(Number(pv))) ? Number(pv) : pv;
        out.push({ kind: ck, params }); return;
      }
      const params = {};
      r.querySelectorAll('.exf [data-k]').forEach(el => { params[el.dataset.k] = el.tagName === 'SELECT' ? el.value : (el.value === '' ? null : Number(el.value)); });
      out.push({ kind: k, params });
    });
    return out;
  }
  function setupErr(msg) { $('setupMsg').className = 'msg err'; $('setupMsg').textContent = msg; }
  async function doSetup() {
    const name = $('coName').value.trim();
    if (!name) return setupErr('请填写企业全名（对照营业执照）');
    if (!MEMBERS.length) return setupErr('请至少添加一名成员');
    if (MEMBERS.filter(m => m.role === 'Operator').length !== 1) return setupErr('必须且仅须一名授权操作员（Operator）');
    if (isSolo() && MEMBERS.some(m => m.role !== 'Operator' && m.role !== 'Supervisor'))
      return setupErr('一人有限责任公司/个人独资企业/个体工商户：设立时仅设操作员与监事；后续有人投资入股再登录后经决议新增股东身份');
    for (const m of MEMBERS) {
      const isOp = m.role === 'Operator';
      if (!m.username || (isOp && (!m.password || m.password.length < 8))) return setupErr(`成员 ${m.realName || m.username || '(未命名)'} 缺登录名或操作员本人登录密码(≥8位)`);
      if (isOp && (!m.opSecret || m.opSecret.length < 8)) return setupErr(`操作员 ${m.username} 须本人自设操作密码(≥8位，重要操作二次认证用)`);
      if (!m.realName.trim()) return setupErr(`成员 ${m.username} 缺真实姓名（实名制）`);
      if (!/^\d{17}[\dXx]$/.test(m.idNumber.trim())) return setupErr(`成员 ${m.username} 身份证号须为18位`);
    }
    const ecName = $('ecName').value.trim();
    if (ecName && (!$('ecPhone').value.trim() || !$('ecRelation').value.trim())) return setupErr('紧急联系人须填关系与联系方式（可留空不设）');
    if (!confirm('请确认你填写的各项是否正确（企业全名/类型/成员实名/认缴额/治理参数/紧急联系人）。\n\n取消 = 返回重新修改\n确认 = 正式载入公司到系统（设立仅一次，入链后不可撤销；此后任何重置/恢复/交接均不清空企业数据）')) return;
    const sub = m => Number(m.subscribed) || 0;
    const accounts = MEMBERS.map(m => {
      const isOp = m.role === 'Operator';
      const a = { username: m.username.trim(), displayName: m.realName.trim(), role: m.role, realName: m.realName.trim(), idNumber: m.idNumber.trim() };
      if (isOp) { a.password = m.password; a.opSecret = m.opSecret; }
      if (sub(m) > 0) { a.partyId = m.username.trim(); a.subscribed = sub(m); }
      return a;
    });
    const rules = [
      { kind: 'Charter.Voting', params: { basis: 'Subscribed', threshold: Number($('voteThreshold').value) } },
      { kind: 'Charter.ExitValuation', params: { method: 'NetAsset', installments: 3 } },
      { kind: 'Charter.Dividend', params: { payoutRatio: Number($('payoutRatio').value) || 1, forceMinRatio: Number($('forceMinRatio').value) || 0 } },
      { kind: 'RoutineAuth', params: { singleLimit: Number($('singleLimit').value) || 0, monthlyCap: Number($('monthlyCap').value) || 0, categories: ['Expense'] } }
    ];
    if ($('coType').value === '合伙企业') {
      const holders = accounts.filter(a => a.subscribed > 0);
      const total = holders.reduce((s, a) => s + a.subscribed, 0);
      if (total > 0) rules.push({ kind: 'Partnership.Allocation', params: { partners: holders.map(a => ({ partyId: a.partyId, ratio: Math.round(a.subscribed / total * 1000000) / 1000000, isNatural: true })) } });
    }
    rules.push(...collectExRules());
    const payload = {
      company: {
        name, type: $('coType').value, registeredCapital: Number($('coCap').value) || 0,
        industryTags: $('coTags').value.split(/[,，]/).map(s => s.trim()).filter(Boolean),
        regionProvince: $('coProv').value, regionCity: $('coCity').value.trim(), regionZone: $('coZone').value,
        vatTaxpayerType: $('coVat').value, vatPeriod: $('coVatPeriod').value, establishedDate: $('coEst').value.trim() || undefined, contributionDeadline: $('coCd').value.trim() || undefined,
        emergencyContact: ecName ? { name: ecName, relation: $('ecRelation').value.trim(), phone: $('ecPhone').value.trim(), canInitiate: $('ecCan').checked, backup: $('ecBackup').value.trim(), docs: $('ecDocs').value.trim() } : {}
      },
      accounts, charterRules: rules,
      whitelist: WLS.filter(w => w.accountNo && w.holder)
    };
    try {
      const j = await api('/api/setup', 'POST', payload);
      $('setupMsg').className = 'msg ok'; $('setupMsg').textContent = '设立完成，事件哈希 ' + j.hash + '。其他成员账号待本人激活：请登录后在「系统管理→组织权限」复制邀请链接发送本人自设密码。请返回登录。';
      const entry = document.getElementById('setupEntry'); if (entry) entry.remove();
      setTimeout(() => { const v = document.getElementById('setupView'); if (v) v.remove(); $('authView').style.display = 'block'; }, 1500);
    } catch (e) { setupErr(e.message); }
  }
  function showSetup() { $('authView').style.display = 'none'; $('setupView').style.display = 'block'; if (!MEMBERS.length) loadPreset(true); }
  function hideSetup() { const v = document.getElementById('setupView'); if (v) v.style.display = 'none'; $('authView').style.display = 'block'; }
  // 向导 DOM 仅在本文件被加载（=尚未设立）时注入
  const host = document.createElement('div');
  host.innerHTML = `
<div id="setupView" class="panel setup-wide" style="display:none">
  <div class="row" style="justify-content:space-between">
    <h2>公司设立向导（可视化填写 · 全员实名 · 仅一次）</h2>
    <button class="ghost" onclick="hideSetup()">← 返回登录</button>
  </div>
  <h3>第一步 · 选类型载入模板</h3>
  <div class="row">
    <select id="setupPreset">
      <option value="llc-multi">有限责任公司（多人）</option>
      <option value="llc-solo">一人有限责任公司（老板单账号）</option>
      <option value="joint">股份有限公司</option>
      <option value="sole">个人独资企业（无限责任）</option>
      <option value="partner">合伙企业（先分后税）</option>
      <option value="individual">个体工商户（经营所得减半）</option>
      <option value="foreign">外商投资企业</option>
      <option value="branch">分支机构（分公司）</option>
    </select>
    <button class="ghost" onclick="loadPreset()">载入模板</button>
  </div>
  <p class="hint">一人公司=只有一个股东的有限责任公司；个人独资企业/个体工商户承担无限责任、缴经营所得，不是一回事。名称后缀须与类型一致（个体户/个人独资名称不得含“公司”字样）。</p>
  <h3>第二步 · 公司信息（请对照营业执照填写）</h3>
  <div class="grid2">
    <div><label>企业全名（营业执照全称）</label><input id="coName" placeholder="如：玄铁栈道科技有限责任公司"></div>
    <div><label>企业类型</label><select id="coType" onchange="onTypeChange()">
      <option>有限责任公司</option><option>一人有限责任公司</option><option>股份有限公司</option><option>个人独资企业</option>
      <option>合伙企业</option><option>个体工商户</option><option>外商投资企业</option><option>分支机构</option>
    </select></div>
    <div><label>注册资本（元）</label><input id="coCap" type="number" value="1000000"></div>
    <div><label>行业标签（逗号分隔）</label><input id="coTags" value="软件"></div>
    <div><label>营业执照所在地·省</label><select id="coProv"></select></div>
    <div><label>市/县（营业执照住所）</label><input id="coCity" placeholder="如：南阳市"></div>
    <div><label>城建税地区档（按实际所在地）</label><select id="coZone"><option value="Urban">市区 7%</option><option value="CountyTown">县城、镇 5%</option><option value="Other">其他地区 1%</option></select></div>
    <div><label>增值税纳税人身份</label><select id="coVat"><option value="SmallScale">小规模纳税人（月销售额≤10万免征）</option><option value="General">一般纳税人（销项−进项−留抵）</option></select></div>
    <div><label>小规模申报期</label><select id="coVatPeriod"><option value="Month">按月（起征点10万/月）</option><option value="Quarter">按季（起征点30万/季）</option></select></div>
    <div><label>成立日期（营业执照）</label><input id="coEst" placeholder="YYYY-MM-DD"></div>
    <div><label>认缴出资期限（有限公司≤成立+5年）</label><input id="coCd" placeholder="YYYY-MM-DD"></div>
  </div>
  <p class="hint">地区档决定城建税税率（全国统一三档），教育费附加3%＋地方教育附加2%全国一致；小规模/小微/个体六税两费减半至2027底。纳税人身份决定增值税算法：小规模按累计销售额口径，一般纳税人按销项进项留抵口径（销售/收入事件须选13%/9%/6%/0%销项税率）。2024-07-01后设立的有限公司出资期限超5年将被拒绝（新公司法第47条）。</p>
  <h3>第三步 · 成员名单（全员实名：真实姓名 + 身份证号）</h3>
  <p class="hint">股东人数不限，点「增加成员」添加；一人公司老板在 Operator 行填认缴额即兼唯一股东。身份证号仅用于实名存证，界面与接口一律脱敏。</p>
  <p class="hint" id="soloHint" style="display:none;color:var(--warn)"><b>独资类主体（一人有限责任公司/个人独资企业/个体工商户）：设立时默认仅操作员+监事。</b>老板兼股东/董事以操作员身份承载；后续有人投资入股，登录后经决议新增股东身份。监事依法可不设（删除监事行即可）。</p>
  <table id="memberTable">
    <thead><tr><th>角色</th><th>登录名</th><th>密码（仅操作员本人自设）</th><th>真实姓名</th><th>身份证号</th><th>认缴额（股东填）</th><th></th></tr></thead>
    <tbody></tbody>
  </table>
  <button class="ghost" onclick="addMember()">＋ 增加成员</button>
  <h3>第四步 · 治理参数</h3>
  <div class="grid2">
    <div><label>表决通过门槛</label><select id="voteThreshold"><option value="0.5">过半数（50%）</option><option value="0.6667">三分之二（66.67%）</option></select></div>
    <div><label>例行授权单笔上限（元）</label><input id="singleLimit" type="number" value="5000"></div>
    <div><label>例行授权月度累计（元）</label><input id="monthlyCap" type="number" value="20000"></div>
    <div><label>分红分配比例（0–1）</label><input id="payoutRatio" type="number" step="0.01" value="1"></div>
    <div><label>强制分红下限（0–1，0=不强制）</label><input id="forceMinRatio" type="number" step="0.01" value="0.6"></div>
  </div>
  <h3>第五步 · 付款白名单（可后补）</h3>
  <table id="wlTable"><thead><tr><th>收款账号</th><th>户名</th><th></th></tr></thead><tbody></tbody></table>
  <button class="ghost" onclick="addWl()">＋ 增加白名单账户</button>
  <h3>第六步 · 紧急联系人（可空；操作员失联/重病/失能/去世时的接管申请通道）</h3>
  <p class="hint">紧急联系人不自动成为操作员，也不自动取得企业数据查看权或经营决策权；仅在被授权时可发起紧急接管申请，须提交死亡/失能证明与继承/授权法律材料核验。</p>
  <div class="grid2">
    <div><label>紧急联系人姓名</label><input id="ecName" placeholder="可空"></div>
    <div><label>与企业/经营者的关系</label><input id="ecRelation" placeholder="如：配偶/子女/委托律师"></div>
    <div><label>联系方式</label><input id="ecPhone" placeholder="手机号"></div>
    <div><label>备用联系渠道</label><input id="ecBackup" placeholder="备用电话/邮箱/微信"></div>
    <div><label>是否有权发起紧急接管申请</label><select id="ecCan"><option value="1">是</option><option value="0">否</option></select></div>
    <div><label>需核验的身份与授权文件</label><input id="ecDocs" placeholder="如：死亡证明+继承公证/授权委托"></div>
  </div>
  <details style="margin:12px 0"><summary class="hint">高级：额外章程条款（可空；合伙企业分配比例已按认缴自动生成）</summary>
    <div id="exRules"></div>
    <button class="ghost" onclick="addExRule()">＋ 增加一条条款</button>
  </details>
  <button onclick="doSetup()">全体实名确认 · 设立入链</button>
  <div id="setupMsg" class="msg"></div>
</div>`;
  while (host.firstChild) document.body.appendChild(host.firstChild);
  // 2.3.0 全国31省级行政区（与税务地区库同源）；默认河南省
  const PROVS = ['北京市','天津市','河北省','山西省','内蒙古自治区','辽宁省','吉林省','黑龙江省','上海市','江苏省','浙江省','安徽省','福建省','江西省','山东省','河南省','湖北省','湖南省','广东省','广西壮族自治区','海南省','重庆市','四川省','贵州省','云南省','西藏自治区','陕西省','甘肃省','青海省','宁夏回族自治区','新疆维吾尔自治区'];
  document.getElementById('coProv').innerHTML = PROVS.map(p => `<option${p === '河南省' ? ' selected' : ''}>${p}</option>`).join('');
  // ecCan 用 select 承载布尔：读取时转换
  const ecCanEl = document.getElementById('ecCan');
  Object.defineProperty(ecCanEl, 'checked', { get: () => ecCanEl.value === '1' });
  window.showSetup = showSetup; window.hideSetup = hideSetup; window.addMember = addMember; window.delMember = delMember;
  window.addWl = addWl; window.delWl = delWl; window.loadPreset = loadPreset; window.doSetup = doSetup;
  window.addExRule = addExRule; window.exFields = exFields; window.onTypeChange = onTypeChange;
  window.MEMBERS = MEMBERS; window.WLS = WLS;
  // MEMBERS/WLS 被重新赋值时同步到 window（inline oninput 依赖全局）
  const sync = () => { window.MEMBERS = MEMBERS; window.WLS = WLS; };
  const _am = addMember, _lm = loadPreset, _ot = onTypeChange;
  window.addMember = m => { _am(m); sync(); };
  window.loadPreset = s => { _lm(s); sync(); };
  window.onTypeChange = () => { _ot(); sync(); };
  window.delMember = i => { delMember(i); sync(); };
})();