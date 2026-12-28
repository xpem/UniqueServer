#!/usr/bin/env python3
"""
Simulação das incursões do golem (proposta em docs/PEDIDO-BACKEND-INCURSOES.md, no repositório do front).

Reaproveita o jogador de simulate_economy.py e acrescenta depósitos e incursões, com sorteio (Monte Carlo).
Usa Shards:Balance:Incursions do appsettings.json; enquanto a seção não existir, usa PROPOSAL, abaixo.
Não altera nada: só imprime tabelas em Markdown.

    python Shards/Tools/simulate_incursions.py --runs 200 --days 180

Simplificações: gemas brutas das minas nunca faltam (sobram na economia real); a munição é feita na hora do uso; metade do quartzo
vai para munição enquanto há mina, produção ou vagonete a comprar, e tudo depois disso. Fora: missões, diárias, poções, GemAttack.
"""
import argparse
import math
import random
import statistics
import sys
from concurrent.futures import ProcessPoolExecutor

import simulate_economy as eco

PROPOSAL = {
    'PrizePerDefense': 40, 'QuartzPerCounterPoint': 20,
    'Capacity': {'Base': 20, 'PerLevel': 10, 'MaxLevel': 3},
    'Routes': [
        {'Route': 1, 'MaxTier': 1, 'ChamberMinutes': 460, 'FuelPerChamber': 70, 'CounterRatio': 0.05, 'XpPerChamber': 5, 'Defenses': [15, 20, 25]},
        {'Route': 2, 'MaxTier': 2, 'ChamberMinutes': 705, 'FuelPerChamber': 200, 'CounterRatio': 0.1, 'XpPerChamber': 10, 'Defenses': [20, 25, 35, 40]},
        {'Route': 3, 'MaxTier': 3, 'ChamberMinutes': 900, 'FuelPerChamber': 300, 'CounterRatio': 0.2, 'XpPerChamber': 15, 'Defenses': [25, 35, 40, 45, 55]},
    ],
}
PROPOSED_REQUIREMENTS = {('Incursions', 1): 22, ('Incursions', 2): 26, ('Incursions', 3): 30,
                         ('GolemCapacity', 1): 24, ('GolemCapacity', 2): 28, ('GolemCapacity', 3): 32}
PROFILES = [('4x por dia', 4), ('diário', 1), ('a cada 2 dias', 0.5)]
NEW_SKILLS = ('Deposits', 'Incursions', 'GolemCapacity')


class World:
    def __init__(self, raw):
        self.cfg = eco.Cfg(raw)
        self.inc = raw['Incursions']
        self.routes = {r['Route']: r for r in self.inc['Routes']}
        self.element = {o['Ore']: o.get('Element') for o in raw['Ores']}
        self.kind = {o['Ore']: o['Kind'] for o in raw['Ores']}
        self.deposits = self.cfg.deposit_ores
        self.ores = {o['Ore']: o.get('Incursion') or o['Deposit'] for o in raw['Ores'] if o.get('Incursion') or o.get('Deposit')}
        self.matrix = {(e['Attacker'], e['Defender']): e['Multiplier'] for e in raw['Combat']['Effectiveness']}
        self.req = {(r['Skill'], r['Level']): r['MinPlayerLevel'] for r in raw['SkillRequirements']}
        for key, level in PROPOSED_REQUIREMENTS.items():
            self.req.setdefault(key, level)
        self.pol_q = sum(c['Quantity'] for c in self.cfg.workshop['Polished']['Cost'])
        self.fac_q = eco.faceted_unit(self.cfg)[1]
        self.explore_max = raw['Explore']['MaxEnergy']
        self.explore_hour = 3600 / raw['Explore']['SecondsPerPoint']
        self._cost = {}

    def mult(self, a, d):
        return self.matrix.get((self.element[a], self.element[d]), 1.0)

    def attack(self, ore, stage):
        """Maior dano por gema das minas contra a câmara (ou depósito) deste minério."""
        return max(self.cfg.attack[g][stage] * self.mult(g, ore) for g in eco.GEMS)

    def absorb(self, ore, stage):
        return max(self.cfg.defense[g][stage] / self.mult(ore, g) for g in eco.GEMS)

    def chamber_options(self, ore, defense, ratio, stages):
        """{espaços: menor custo em quartzo} para vencer a câmara, sem o custo fixo."""
        out = {}
        counter = defense * ratio
        ap, af = self.attack(ore, 'Polished'), self.attack(ore, 'Faceted')
        dp = self.absorb(ore, 'Polished')
        for f in range(0, (math.ceil(defense / af) if 'Faceted' in stages else 0) + 1):
            left = max(0, defense - f * af)
            if left and 'Polished' not in stages:
                continue
            p = math.ceil(left / ap - 1e-9)
            for d in range(0, math.ceil(counter / dp) + 1):
                quartz = f * self.fac_q + (p + d) * self.pol_q + math.ceil(max(0, counter - d * dp) * self.inc['QuartzPerCounterPoint'])
                slots = f + p + d
                out[slots] = min(out.get(slots, 1e9), quartz)
        return out

    def route_cost(self, route, ores, capacity, stages=('Polished', 'Faceted')):
        """Quartzo mínimo (munição, contra-ataque e custo fixo) para limpar a rota nessa capacidade; None se não couber."""
        key = (route, tuple(ores), capacity, stages)
        if key not in self._cost:
            r = self.routes[route]
            best = {0: 0}
            for ore, defense in zip(ores, r['Defenses']):
                nxt = {}
                for s, q in best.items():
                    for s2, q2 in self.chamber_options(ore, defense, r['CounterRatio'], stages).items():
                        if s + s2 <= capacity:
                            nxt[s + s2] = min(nxt.get(s + s2, 1e9), q + q2)
                best = nxt
            self._cost[key] = min(best.values()) + r['FuelPerChamber'] * len(r['Defenses']) if best else None
        return self._cost[key]

    def deposit_cost(self, ore, defense, ratio):
        """Derruba e defende só com polidas (no depósito não há limite de espaço)."""
        return (math.ceil(defense / self.attack(ore, 'Polished')) + math.ceil(defense * ratio / self.absorb(ore, 'Polished'))) * self.pol_q

    def draw(self, rng, pool):
        return rng.choices(pool, [self.ores[o]['Weight'] for o in pool])[0]

    def draw_route(self, rng, route, have):
        top = self.routes[route]['MaxTier']
        pool = [o for o, d in self.ores.items() if d['Tier'] <= top]
        out = []
        n = len(self.routes[route]['Defenses'])
        for i in range(n):
            options = pool
            if i == n - 1:
                options = [o for o in pool if self.ores[o]['Tier'] == top]
                options = [o for o in options if o not in have] or options
            options = [o for o in options if not out or o != out[-1]] or options
            out.append(self.draw(rng, options))
        return out


def allocate(w, p, strategy, incursions):
    level = w.cfg.level_for_xp(p.xp)

    def ok(skill, top):
        nxt = p.skills[skill] + 1
        return nxt <= top and level >= w.req.get((skill, nxt), 0)
    if ok('Workshop', w.cfg.workshop_max_level):
        return 'Workshop'
    if ok('Deposits', 3):
        return 'Deposits'
    if incursions and p.skills['Incursions'] < p.skills['Deposits'] and ok('Incursions', len(w.routes)):
        return 'Incursions'
    if incursions and p.skills['GolemCapacity'] < p.skills['Incursions'] and ok('GolemCapacity', w.inc['Capacity']['MaxLevel']):
        return 'GolemCapacity'
    return eco.allocate_skill(w.cfg, p, strategy)


def play(w, visits, days, incursions, seed):
    rng = random.Random(seed)
    cfg = w.cfg
    s = eco.Strategy('', visits, gems=True, gem_mines=(2, 3, 4), active_on_gem=False)
    p = eco.Player()
    p.mines.append(eco.Mine(1, capacity=cfg.mines[1]['CartCapacity']))
    p.skills.update({k: 0 for k in NEW_SKILLS})
    gap = round(24 / visits)
    war = 0.0
    explore = float(w.explore_max)
    raw = {o: 0 for o in (w.ores if incursions else w.deposits)}  # sem incursões, os exclusivos delas não contam
    facets = set()
    offers, opened, routes, golem_until = None, [], {}, 0  # offers: None = ainda não sorteadas nesta semana
    st = {'first': {}, 'clears': {1: 0, 2: 0, 3: 0}, 'spent_inc': 0.0, 'spent_dep': 0.0, 'broken': 0, 'amethyst': 0, 'inc_xp': 0,
          'levels': {}, 'done': None, 'tail_income': 0.0, 'tail_inc': 0.0, 'tail_dep': 0.0, 'tail_clears': {1: 0, 2: 0, 3: 0}, 'tail_broken': 0}
    tail_from = days - 28

    def have():
        return {o for o in raw if raw[o] > 0 or o in facets}

    for hour in range(days * 24):
        day = hour // 24 + 1
        explore = min(w.explore_max, explore + w.explore_hour)
        p.energy = min(cfg.max_energy + p.skills['MaxEnergy'] * cfg.energy_skill_points, p.energy + cfg.energy_per_hour)
        if hour % 168 == 0:
            offers, routes = None, {}
        if hour % 24 == 23:
            st['levels'][day] = cfg.level_for_xp(p.xp)
        if (hour - 8) % gap:
            continue

        before = p.gross_quartz
        for mine in p.mines:
            eco.collect_cart(cfg, p, mine, hour)
        eco.mine_active(cfg, p, s)
        while eco.skill_points_available(cfg, p) > 0:
            skill = allocate(w, p, s, incursions)
            if skill is None:
                break
            p.skills[skill] += 1
        income = p.gross_quartz - before
        structural = bool(eco.pending_structural_costs(cfg, p, s)) or len(p.mines) < len(cfg.mines)
        fighting = p.skills['Deposits'] > 0
        share = 0 if not fighting else 0.5 if structural else 1
        if share == 1:
            war += p.quartz
            p.quartz = 0
        else:
            war += income * share
            p.quartz -= income * share
        while eco.try_purchases(cfg, p, s, hour):
            pass
        tail = day > tail_from
        st['tail_income'] += income if tail else 0
        if not fighting:
            continue
        for g in eco.GEMS:
            raw[g] = max(raw[g], 1 if p.raw[g] >= 1 else 0)

        need = lambda o: w.kind[o] == 'Exclusive' and o not in facets and raw[o] < 15
        # depósitos: 3 ofertas por semana e a troca grátis se faltar carta e nenhuma oferta servir
        if offers is None:
            pool = [o for o, d in w.deposits.items() if d['Tier'] <= p.skills['Deposits']]
            offers = [w.draw(rng, pool) for _ in range(3)]
            missing = [o for o in pool if w.kind[o] == 'Exclusive' and o not in facets and raw[o] < 15]
            if missing and not set(missing) & set(offers):
                offers[0] = w.draw(rng, [o for o in pool if o != offers[0]])
        for o in sorted(offers, key=lambda o: (not need(o), -w.ores[o]['Tier'])):
            backlog = sum(math.ceil(d[1] / w.deposits[d[0]]['UnitsPerEnergy']) for d in opened)
            if len(opened) >= 3 or (not need(o) and backlog > 200):
                continue
            tier = eco.tier_of(cfg, w.ores[o]['Tier'])
            cost = w.deposit_cost(o, tier['Defense'], tier['CounterRatio'])
            if cost + (0 if need(o) or len(facets) == len(raw) else w.fac_q) > war:
                continue
            war -= cost
            offers.remove(o)
            opened.append([o, eco.stock_of(cfg, o)])
            st['spent_dep'] += cost
            st['broken'] += 1
            if tail:
                st['tail_dep'] += cost
                st['tail_broken'] += 1
            break
        # incursões: uma por vez, da mais fácil para a mais difícil
        if incursions and p.skills['Incursions'] and hour >= golem_until:
            for r in range(1, p.skills['Incursions'] + 1):
                if routes.get(r) == 'done':
                    continue
                ores = routes.setdefault(r, w.draw_route(rng, r, have()))
                cap = w.inc['Capacity']['Base'] + w.inc['Capacity']['PerLevel'] * p.skills['GolemCapacity']
                cost = w.route_cost(r, ores, cap)
                # a primeira vez de cada rota e o minério que falta vêm antes das cartas; o resto guarda o quartzo da próxima carta
                hurry = r not in st['first'] or any(need(o) for o in ores)
                if cost is None or cost + (0 if hurry or len(facets) == len(raw) else w.fac_q) > war:
                    continue
                war -= cost
                routes[r] = 'done'
                conf = w.routes[r]
                golem_until = hour + conf['ChamberMinutes'] * len(ores) / 60
                for ore, defense in zip(ores, conf['Defenses']):  # creditado no envio: adianta no máximo uma visita
                    units = round(defense * w.inc['PrizePerDefense'] / w.ores[ore]['Value'])
                    raw[ore] += units
                    st['amethyst'] += units if ore == 'Amethyst' else 0
                xp = conf['XpPerChamber'] * len(ores)
                p.xp += xp
                st['inc_xp'] += xp
                st['clears'][r] += 1
                st['spent_inc'] += cost
                st['first'].setdefault(r, day)
                if tail:
                    st['tail_inc'] += cost
                    st['tail_clears'][r] += 1
                break

        # cartas: facetar o que falta (15 brutas e o custo das duas receitas)
        for o in raw:
            enough = raw[o] + p.raw.get(o, 0) >= 15
            if o not in facets and enough and war >= w.fac_q:
                war -= w.fac_q
                facets.add(o)
                if w.kind[o] == 'Exclusive':
                    raw[o] -= 15
        if st['done'] is None and len(facets) == len(raw):
            st['done'] = day

        opened.sort(key=lambda d: not need(d[0]))
        for d in opened:
            rate = w.deposits[d[0]]['UnitsPerEnergy']
            points = min(math.floor(explore), math.ceil(d[1] / rate))
            units = min(d[1], points * rate)
            explore -= points
            d[1] -= units
            raw[d[0]] += units
            p.xp += points
        opened = [d for d in opened if d[1] > 0]
    st['skills'] = dict(p.skills)
    return st


def play_many(w, visits, days, incursions, runs):
    return [play(w, visits, days, incursions, i) for i in range(runs)]


def med(values):
    known = sorted(v if v is not None else 10 ** 6 for v in values)
    m = known[len(known) // 2]
    return '-' if m == 10 ** 6 else f'{m:.0f}'


def pct(values, q):
    known = sorted(v if v is not None else 10 ** 6 for v in values)
    m = known[min(len(known) - 1, int(len(known) * q))]
    return '-' if m == 10 ** 6 else f'{m:.0f}'


def report_costs(w, runs):
    print('\n### Custo de limpar cada rota, por capacidade\n')
    print('Quartzo mínimo com gemas das minas (lapidação, contra-ataque e custo fixo). Média dos sorteios; entre parênteses, sorteios em que a rota cabe.\n')
    rng = random.Random(1)
    rows = []
    for route in w.routes:
        draws = [w.draw_route(rng, route, set(w.ores)) for _ in range(runs)]
        for label, stages in (('só polidas', ('Polished',)), ('misturando', ('Polished', 'Faceted')), ('só facetadas no ataque', ('Faceted',))):
            row = [route, label]
            for level in range(w.inc['Capacity']['MaxLevel'] + 1):
                cap = w.inc['Capacity']['Base'] + level * w.inc['Capacity']['PerLevel']
                costs = [c for c in (w.route_cost(route, d, cap, stages) for d in draws) if c is not None]
                row.append(f'{eco.fmt(statistics.mean(costs))} ({len(costs) / runs:.0%})' if costs else 'não cabe')
            rows.append(row)
    caps = [w.inc['Capacity']['Base'] + i * w.inc['Capacity']['PerLevel'] for i in range(w.inc['Capacity']['MaxLevel'] + 1)]
    print(eco.table(rows, ['rota', 'gemas'] + [f'{c} espaços' for c in caps], True))


def report_players(w, runs, days):
    print(f'\n### Jogador ao longo de {days} dias ({runs} sorteios por linha; dias em mediana)\n')
    a, b, jobs = [], [], {}
    with ProcessPoolExecutor(max_workers=4) as pool:
        for name, visits in PROFILES:
            for inc in (False, True):
                jobs[name, inc] = pool.submit(play_many, w, visits, days, inc, runs)
        results = {k: j.result() for k, j in jobs.items()}
    for name, visits in PROFILES:
        for inc in (False, True):
            res = results[name, inc]
            mean = lambda f: statistics.mean(f(r) for r in res)
            a.append([name, 'sim' if inc else 'não', *(f'{mean(lambda r, d=d: r["levels"][d]):.0f}' for d in (30, 60, 90, days)),
                      *(med([r['first'].get(k) for r in res]) if inc else '-' for k in (1, 2, 3)),
                      med([r['done'] for r in res]), pct([r['done'] for r in res], .9)])
            b.append([name, 'sim' if inc else 'não', eco.fmt(mean(lambda r: r['tail_income']) / 4), eco.fmt(mean(lambda r: r['tail_inc']) / 4),
                      eco.fmt(mean(lambda r: r['tail_dep']) / 4), *(f'{mean(lambda r, k=k: r["tail_clears"][k]) / 4:.2f}' for k in (1, 2, 3)),
                      f'{mean(lambda r: r["tail_broken"]) / 4:.1f}', f'{mean(lambda r: r["amethyst"]) / days * 7 / 20:.1f}'])
    print(eco.table(a, ['perfil', 'incursões', 'nível d30', 'd60', 'd90', f'd{days}', '1ª rota 1 (dia)', '1ª rota 2', '1ª rota 3', 'todos os minérios facetados (dia)', '90% dos jogadores até o dia'], True))
    print('\n**Por semana, nos últimos 28 dias:**\n')
    print(eco.table(b, ['perfil', 'incursões', 'renda de quartzo', 'gasto em incursões', 'gasto em depósitos', 'rota 1', 'rota 2', 'rota 3', 'depósitos abertos', 'Elixires possíveis com a ametista das rotas'], True))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--days', type=int, default=180)
    ap.add_argument('--runs', type=int, default=200)
    ap.add_argument('--config', default=eco.CONFIG)
    ap.add_argument('--capacity', help='compara outra capacidade: inicial,por nível (ex.: 20,15)')
    a = ap.parse_args()
    sys.stdout.reconfigure(encoding='utf-8')
    raw = eco.load_config(a.config)
    raw.setdefault('Incursions', PROPOSAL)
    if a.capacity:
        base, per = map(int, a.capacity.split(','))
        raw['Incursions']['Capacity'].update(Base=base, PerLevel=per)
    w = World(raw)
    report_costs(w, 2000)
    report_players(w, a.runs, a.days)


if __name__ == '__main__':
    sys.exit(main())
