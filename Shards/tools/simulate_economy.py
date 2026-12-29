#!/usr/bin/env python3
"""
Simulação da economia do Shards.

Lê o balanceamento REAL de UniqueServer/appsettings.json (seção Shards:Balance), então os números nunca divergem do jogo.
Usa valores ESPERADOS (sem sorteio) e passos de 1 hora. Nas seções 1 a 5 a energia ainda é gasta na própria mina, como antes dos veios;
a seção 6 simula vários jogadores ao mesmo tempo, com os veios, compara e mede a taxa e as ampliações. Não altera nada no projeto: só imprime relatórios.

Uso:
    python Shards/tools/simulate_economy.py            # tudo
    python Shards/tools/simulate_economy.py --days 90  # horizonte da linha do tempo
    python Shards/tools/simulate_economy.py --markdown # saída em Markdown (para colar em documentos)
    python Shards/tools/simulate_economy.py --only-veins # só as seções 6 e 7 (veios), as mais demoradas

O que NÃO está modelado (de propósito): recompensas de missões e diárias, o mercado (não existe), depósitos (ainda não existem),
o tempo que o jogador demora para decidir. Os depósitos entram só como análise paramétrica (seção 3).
"""
import argparse
import json
import math
import os
import random
import sys
from concurrent.futures import ProcessPoolExecutor
from dataclasses import dataclass, field

CONFIG = os.path.join(os.path.dirname(__file__), '..', '..', 'UniqueServer', 'appsettings.json')
GEMS = ['Sapphire', 'Ruby', 'Emerald']  # ordem de compra das produções (do mais barato ao mais caro)


# ----------------------------------------------------------------------------- configuração
def load_config(path=CONFIG):
    with open(path, encoding='utf-8-sig') as f:
        return json.load(f)['Shards']['Balance']


class Cfg:
    def __init__(self, raw):
        e = raw['Energy']
        self.max_energy = e['MaxEnergy']
        self.energy_per_hour = 3600 / e['SecondsPerPoint']
        self.xp_first = raw['Experience']['XpFirstLevel']
        self.dd_per_level = raw['DoubleDrop']['ChancePerLevel']
        self.dd_max = raw['DoubleDrop']['MaxLevel']
        gem_attack = raw.get('GemAttack', {})
        energy_skill = raw.get('MaxEnergySkill', {})
        self.energy_skill_max = energy_skill.get('MaxLevel', 0)
        self.energy_skill_points = energy_skill.get('PointsPerLevel', 0)
        self.explore_skill_max = raw.get('MaxExploreEnergySkill', {}).get('MaxLevel', 0)
        self.gem_attack_max = gem_attack.get('MaxLevel', 0)
        self.gem_attack_per_level = gem_attack.get('BonusPerLevel', 0)
        self.slots_base = raw['MineSlots']['BaseSlots']
        self.slots_max = raw['MineSlots']['MaxLevel']
        self.mines = {m['MineNumber']: m for m in raw['Mines']}
        self.cart_upgrades = sorted(raw['CartUpgrades'], key=lambda u: u['Level'])
        self.workshop = {w['Stage']: w for w in raw['Workshop']}
        self.productions = {}
        for p in raw['Productions']:
            total = sum(d['Chance'] for d in p['Drops'])
            self.productions[p['Focus']] = {
                'cost': sum(c['Quantity'] for c in p['SwitchCost']),
                'drops': [(d['Ore'], d['Chance'] / total, d['Xp']) for d in p['Drops']],
            }
        self.attack = {o['Ore']: o.get('Attack', {}) for o in raw.get('Ores', [])}
        self.defense = {o['Ore']: o.get('Defense', {}) for o in raw.get('Ores', [])}
        matrix = [e['Multiplier'] for e in raw.get('Combat', {}).get('Effectiveness', [])]
        self.advantage = max([m for m in matrix if m > 1] or [1.0])     # maior vantagem da matriz de efetividade
        self.disadvantage = min([m for m in matrix if 0 < m < 1] or [1.0])  # maior desvantagem (ignora imunidade)
        self.epc = raw.get('Combat', {}).get('EnergyPerCounterPoint', 3)  # energia de exploração por ponto de contra-ataque não absorvido
        self.tiers = sorted(raw.get('Deposits', {}).get('Tiers', []), key=lambda t: t['Tier'])
        self.prize_per_defense = raw.get('Deposits', {}).get('PrizePerDefense', 30)
        # minérios que aparecem em depósitos: raridade, peso, valor (q-eq.) e unidades por ponto de energia de exploração
        self.deposit_ores = {o['Ore']: o['Deposit'] for o in raw.get('Ores', []) if o.get('Deposit')}
        self.skill_requirements = raw.get('SkillRequirements', [])
        potions = raw.get('Potions', {})
        self.potions = {r['Type']: r for r in potions.get('Recipes', [])}
        self.potion_uses = potions.get('UsesPerBarPerDay', 0)
        self.collection = raw.get('Collection', {'Stages': []})
        self.alchemy_max = max([r['Level'] for r in self.potions.values()] or [0])
        self.veins = raw.get('Veins')
        self.vein_sizes = [self.veins['Capacity']] + [u['Capacity'] for u in sorted(raw['VeinUpgrades'], key=lambda u: u['Level'])] if self.veins else []
        self.cart_max_level = len(self.cart_upgrades)
        self.workshop_max_level = len(self.workshop)

    def xp_for_level(self, n):
        return self.xp_first * n * (n + 1) / 2

    def level_for_xp(self, xp):
        n = 0
        while self.xp_for_level(n + 1) <= xp:
            n += 1
        return n

    def expected_per_roll(self, focus):
        """(quartzo, gema) esperados por minério da produção, e o XP esperado por mineração ativa."""
        prod = self.productions[focus]
        quartz = sum(c for ore, c, _ in prod['drops'] if ore == 'Quartz')
        gem = sum(c for ore, c, _ in prod['drops'] if ore != 'Quartz')
        xp = sum(c * x for _, c, x in prod['drops'])
        return quartz, gem, xp


# ----------------------------------------------------------------------------- estado do jogador simulado
@dataclass
class Mine:
    number: int
    production: str = 'Quartz'
    cart_level: int = 0
    capacity: int = 100
    last_collect_hour: float = 0.0


@dataclass
class Player:
    quartz: float = 0.0
    raw: dict = field(default_factory=lambda: {g: 0.0 for g in GEMS})
    polished: dict = field(default_factory=lambda: {g: 0.0 for g in GEMS})
    faceted: dict = field(default_factory=lambda: {g: 0.0 for g in GEMS})
    mines: list = field(default_factory=list)
    skills: dict = field(default_factory=lambda: {'DoubleDrop': 0, 'MineSlots': 0, 'CartCapacity': 0, 'Workshop': 0, 'MaxEnergy': 0, 'Alchemy': 0})
    potion_day: int = -1
    potion_uses: int = 0
    potions_used: int = 0
    cards: set = field(default_factory=set)   # (gema, estágio) já obtidos
    collection_quartz: float = 0.0            # quartzo recebido da coleção
    xp: float = 0.0
    energy: float = 100.0
    gross_quartz: float = 0.0   # quartzo que entrou (sem contar o que foi gasto)
    spent_quartz: float = 0.0
    gross_gems: float = 0.0     # gemas brutas que entraram
    log: dict = field(default_factory=dict)


def skill_points_available(cfg, p):
    return cfg.level_for_xp(p.xp) - sum(p.skills.values())


def slots(cfg, p):
    return cfg.slots_base + min(p.skills['MineSlots'], cfg.slots_max)


# ----------------------------------------------------------------------------- estratégias
@dataclass
class Strategy:
    name: str
    visits_per_day: float      # 4 = a cada 6 h, 1 = diário, 0,5 = a cada 2 dias
    gems: bool                 # troca minas para gemas?
    craft: bool = False        # lapida com o excedente?
    craft_reserve: float = 1500  # quartzo mínimo mantido antes de lapidar (e nunca abaixo da próxima compra estrutural)
    gem_mines: tuple = (2, 3, 4, 5)  # quais minas viram gema (as outras ficam em quartzo)
    active_on_gem: bool = True       # a mineração ativa usa a mina de gema (True) ou a de quartzo (False)
    collect: bool = False            # persegue a coleção: abre a oficina assim que pode e lapida o que falta sem guardar reserva
    collection_pay: bool = False     # recebe as recompensas da coleção
    potion: str = ''                 # poção usada todo dia para mineração ('' = nenhuma); a ametista do Elixir é dada como disponível


def skill_level(cfg, skill, level):
    """Nível do jogador exigido para subir a skill até o nível dado."""
    return next((r['MinPlayerLevel'] for r in cfg.skill_requirements if r['Skill'] == skill and r['Level'] == level), 0)


def allocate_skill(cfg, p, strategy):
    """Um ponto de habilidade: espaços de mina primeiro (se faltam), depois vagonete, oficina (se lapida), teto de energia e drop duplo."""
    if p.skills['MineSlots'] < cfg.slots_max and len(p.mines) >= slots(cfg, p):
        return 'MineSlots'
    if strategy.potion and p.skills['Alchemy'] < 1 and p.skills['Workshop'] >= 1 and cfg.level_for_xp(p.xp) >= skill_level(cfg, 'Alchemy', 1):
        return 'Alchemy'  # as missões puxam a Alquimia assim que ela libera
    if strategy.potion and p.skills['Workshop'] < 1 and cfg.level_for_xp(p.xp) >= skill_level(cfg, 'Workshop', 1):
        return 'Workshop'
    if strategy.collect and p.skills['Workshop'] < cfg.workshop_max_level and cfg.level_for_xp(p.xp) >= skill_level(cfg, 'Workshop', p.skills['Workshop'] + 1):
        return 'Workshop'
    if p.skills['CartCapacity'] < cfg.cart_max_level:
        return 'CartCapacity'
    if strategy.craft and p.skills['Workshop'] < cfg.workshop_max_level:
        return 'Workshop'
    if p.skills['MineSlots'] < cfg.slots_max:
        return 'MineSlots'
    energy_level = next((r['MinPlayerLevel'] for r in cfg.skill_requirements if r['Skill'] == 'MaxEnergy' and r['Level'] == 1), 0)
    if p.skills['MaxEnergy'] < cfg.energy_skill_max and cfg.level_for_xp(p.xp) >= energy_level:
        return 'MaxEnergy'
    if p.skills['DoubleDrop'] < cfg.dd_max:
        return 'DoubleDrop'
    return None


def gem_target(strategy, mine):
    """Quais minas viram gema (strategy.gem_mines), na ordem Safira, Rubi, Esmeralda; as demais ficam em quartzo."""
    if not strategy.gems or mine.number not in strategy.gem_mines:
        return 'Quartz'
    order = sorted(strategy.gem_mines)
    return GEMS[min(order.index(mine.number), len(GEMS) - 1)]


def pending_structural_costs(cfg, p, strategy):
    """Custos das compras estruturais que o jogador já pode fazer (mina, produção, vagonete). A lapidação só usa o que sobra acima delas."""
    costs = []
    nxt = len(p.mines) + 1
    if nxt in cfg.mines and len(p.mines) < slots(cfg, p):
        costs.append(sum(c['Quantity'] for c in cfg.mines[nxt]['UnlockCost']))
    if strategy.gems:
        for mine in p.mines:
            target = gem_target(strategy, mine)
            if mine.production != target:
                costs.append(cfg.productions[target]['cost'])
                break
    cands = [m for m in p.mines if m.cart_level < min(p.skills['CartCapacity'], cfg.cart_max_level)]
    if cands:
        mine = min(cands, key=lambda m: m.cart_level)
        costs.append(sum(c['Quantity'] for c in cfg.cart_upgrades[mine.cart_level]['Cost']))
    return costs


def try_purchases(cfg, p, strategy, hour):
    """Compra o que a estratégia quer, na ordem: minas, produção, vagonete, lapidação. Devolve True se comprou algo."""
    # 1) próxima mina (precisa de espaço e quartzo)
    nxt = len(p.mines) + 1
    if nxt in cfg.mines and len(p.mines) < slots(cfg, p):
        cost = sum(c['Quantity'] for c in cfg.mines[nxt]['UnlockCost'])
        if p.quartz >= cost:
            p.quartz -= cost; p.spent_quartz += cost
            m = cfg.mines[nxt]
            p.mines.append(Mine(nxt, capacity=m['CartCapacity'], last_collect_hour=hour))
            p.log.setdefault(f'mina {nxt}', hour)
            return True

    # 2) produção em gema (estratégias de gema)
    if strategy.gems:
        for mine in p.mines:
            target = gem_target(strategy, mine)
            if mine.production != target:
                cost = cfg.productions[target]['cost']
                if p.quartz >= cost:
                    p.quartz -= cost; p.spent_quartz += cost
                    collect_cart(cfg, p, mine, hour)  # a troca esvazia o vagonete antes
                    mine.production = target
                    p.log.setdefault(f'mina {mine.number} em {target}', hour)
                    return True
                break  # espera juntar para a próxima gema (não pula a ordem)

    # 3) vagonete: a mina de menor nível primeiro (a skill é o teto)
    candidates = [m for m in p.mines if m.cart_level < min(p.skills['CartCapacity'], cfg.cart_max_level)]
    if candidates:
        mine = min(candidates, key=lambda m: m.cart_level)
        up = cfg.cart_upgrades[mine.cart_level]
        cost = sum(c['Quantity'] for c in up['Cost'])
        if p.quartz >= cost:
            p.quartz -= cost; p.spent_quartz += cost
            collect_cart(cfg, p, mine, hour)
            mine.cart_level = up['Level']; mine.capacity = up['Capacity']
            p.log.setdefault(f'vagonete nível {mine.cart_level}', hour)
            return True

    # 4) lapidação com o excedente
    if strategy.craft:
        pending = pending_structural_costs(cfg, p, strategy)
        reserve = max(strategy.craft_reserve, min(pending) if pending else 0)
        if missing_cards(strategy, p):
            reserve = 0
        return try_craft(cfg, p, strategy, hour, reserve)
    return False


def missing_cards(strategy, p):
    return strategy.collect and len(p.cards) < len(GEMS) * 3


def try_craft(cfg, p, strategy, hour, reserve):
    pol = cfg.workshop.get('Polished'); fac = cfg.workshop.get('Faceted')
    gems = sorted(GEMS, key=lambda g: (g, 'Faceted') in p.cards) if strategy.collect else GEMS
    for gem in gems:
        if fac and p.skills['Workshop'] >= fac['Level'] and p.polished[gem] >= fac['InputQuantity']:
            cost = sum(c['Quantity'] for c in fac['Cost'])
            if p.quartz - cost >= reserve:
                p.quartz -= cost; p.spent_quartz += cost
                p.polished[gem] -= fac['InputQuantity']; p.faceted[gem] += 1
                p.log.setdefault('primeira facetada', hour)
                obtain(cfg, p, strategy, gem, 'Faceted', hour)
                return True
    for gem in gems:
        if missing_cards(strategy, p) and fac and p.polished[gem] >= fac['InputQuantity']:
            continue  # já tem as polidas da próxima facetada: guarda o quartzo para ela
        if pol and p.skills['Workshop'] >= pol['Level'] and p.raw[gem] >= pol['InputQuantity']:
            cost = sum(c['Quantity'] for c in pol['Cost'])
            if p.quartz - cost >= reserve:
                p.quartz -= cost; p.spent_quartz += cost
                p.raw[gem] -= pol['InputQuantity']; p.polished[gem] += 1
                p.log.setdefault('primeira polida', hour)
                obtain(cfg, p, strategy, gem, 'Polished', hour)
                return True
    return False


# ----------------------------------------------------------------------------- ações do jogador
def obtain(cfg, p, strategy, gem, stage, hour):
    """Primeira vez que o jogador obtém (gema, estágio): marca a carta e, se a estratégia recebe, paga a recompensa na hora."""
    if (gem, stage) in p.cards:
        return
    p.cards.add((gem, stage))
    if len(p.cards) == len(GEMS) * 3:
        p.log.setdefault('9 cartas', hour)
    if strategy.collection_pay:
        reward = next((r for r in cfg.collection['Stages'] if r['Stage'] == stage), {'Xp': 0, 'Quartz': 0})
        p.quartz += reward['Quartz']; p.collection_quartz += reward['Quartz']; p.xp += reward['Xp']


def add_gems(p, focus, amount):
    if focus in p.raw:
        p.raw[focus] += amount
        p.gross_gems += amount


def collect_cart(cfg, p, mine, hour):
    hours = max(0.0, hour - mine.last_collect_hour)
    rate = cfg.mines[mine.number]['OresPerMinute']
    amount = math.floor(min(mine.capacity, rate * 60 * hours))
    if amount > 0:
        q, g, _ = cfg.expected_per_roll(mine.production)
        p.quartz += amount * q; p.gross_quartz += amount * q
        add_gems(p, mine.production, amount * g)
        mine.last_collect_hour = hour


def mine_active(cfg, p, strategy):
    """Gasta toda a energia na melhor mina (gema, se houver), com o drop duplo esperado."""
    n = math.floor(p.energy)
    if n <= 0:
        return
    gem_mines = [m for m in p.mines if m.production != 'Quartz']
    quartz_mines = [m for m in p.mines if m.production == 'Quartz']
    best = gem_mines[0] if ((strategy.active_on_gem and gem_mines) or not quartz_mines) else quartz_mines[0]
    dig(cfg, p, best.production, n)


def dig(cfg, p, production, n):
    """Gasta n de energia numa produção: minério (com o drop duplo esperado) e XP."""
    q, g, xp = cfg.expected_per_roll(production)
    mult = 1 + cfg.dd_per_level * min(p.skills['DoubleDrop'], cfg.dd_max)
    p.quartz += n * q * mult; p.gross_quartz += n * q * mult
    add_gems(p, production, n * g * mult)
    p.xp += n * xp
    p.energy -= n


def drink(cfg, p, strategy, hour):
    """Cria e usa a poção de mineração do dia, se houver uso, skill e gemas. Devolve True se usou."""
    recipe = cfg.potions.get(strategy.potion)
    if not recipe or p.skills['Alchemy'] < 1 or cfg.level_for_xp(p.xp) < skill_level(cfg, 'Alchemy', recipe['Level']):
        return False
    if p.potion_day != hour // 24:
        p.potion_day, p.potion_uses = hour // 24, 0
    cost = {c['Ore']: c['Quantity'] for c in recipe['Cost'] if c['Ore'] in p.raw}
    if p.potion_uses >= cfg.potion_uses or any(p.raw[g] < q for g, q in cost.items()):
        return False
    for g, q in cost.items():
        p.raw[g] -= q
    p.potion_uses += 1; p.potions_used += 1
    p.energy = min(cfg.max_energy + p.skills['MaxEnergy'] * cfg.energy_skill_points, p.energy + recipe['Energy'])
    return True


def visit(cfg, p, strategy, hour, mine_active=mine_active):
    for mine in p.mines:
        collect_cart(cfg, p, mine, hour)
    mine_active(cfg, p, strategy)
    for gem in GEMS:
        if p.raw[gem] >= 1:
            obtain(cfg, p, strategy, gem, 'Raw', hour)
    while drink(cfg, p, strategy, hour):  # esvazia a barra entre uma poção e outra
        mine_active(cfg, p, strategy)
    while True:
        pts = skill_points_available(cfg, p)
        if pts <= 0:
            break
        s = allocate_skill(cfg, p, strategy)
        if s is None:
            break
        p.skills[s] += 1
    while try_purchases(cfg, p, strategy, hour):
        pass


def simulate(cfg, strategy, days):
    p = Player()
    p.mines.append(Mine(1, capacity=cfg.mines[1]['CartCapacity']))
    gap = round(24 / strategy.visits_per_day)  # intervalo entre visitas, em horas
    timeline = []
    last = {'gq': 0.0, 'gg': 0.0, 'sq': 0.0}
    for day in range(1, days + 1):
        for h in range(24):
            hour = (day - 1) * 24 + h
            p.energy = min(cfg.max_energy + p.skills['MaxEnergy'] * cfg.energy_skill_points, p.energy + cfg.energy_per_hour)
            if (hour - 8) % gap == 0:  # primeira visita às 08:00 do dia 1 (e as anteriores no mesmo ritmo)
                visit(cfg, p, strategy, hour)
        timeline.append({
            'day': day, 'mines': len(p.mines), 'quartz': p.quartz,
            'income_q': p.gross_quartz - last['gq'], 'income_gems': p.gross_gems - last['gg'], 'spent_q': p.spent_quartz - last['sq'],
            'carts': [m.cart_level for m in p.mines], 'prod': [m.production[0] for m in p.mines],
            'raw': sum(p.raw.values()), 'polished': sum(p.polished.values()), 'faceted': sum(p.faceted.values()),
            'level': cfg.level_for_xp(p.xp), 'skills': dict(p.skills),
        })
        last = {'gq': p.gross_quartz, 'gg': p.gross_gems, 'sq': p.spent_quartz}
    return p, timeline


# ----------------------------------------------------------------------------- veios (vários jogadores)
VISIT_MIX = [(4, 0.2), (1, 0.5), (0.5, 0.3)]  # visitas por dia e a fração dos jogadores


@dataclass
class Vein:
    owner: int
    mine: Mine
    capacity: int
    remaining: float
    updated: float            # hora a partir da qual recupera
    occupant: int = -1
    ore: str = ''
    last_mined: float = 0.0   # última mineração ou, sem nenhuma, a ocupação


class VeinWorld:
    """As mesmas regras de GameRules (região Veios), em horas. A recuperação é contínua, sem arredondar.

    fee: a taxa de todas as minas, em %; o dono recebe na hora, e não na coleta. deep: quem amplia o veio de todas as suas minas, desde o
    começo e de graça, até o nível level. O que interessa é o regime estável, e o custo é pequeno perto da renda."""

    def __init__(self, cfg, players, strategies, fee=0, deep=(), level=0):
        self.cfg, self.players, self.strategies = cfg, players, strategies
        v = cfg.veins
        self.fee, self.deep, self.level = fee / 100, set(deep), level
        self.recovery_hours, self.reopen = v['RecoveryDays'] * 24, v['ReopenPercent']
        self.vacancy, self.abandoned = v['VacancyHours'], v['AbandonedProduction']
        self.veins, self.current = {}, {}
        self.stats = []  # (hora, jogador, evento, quantidade)
        self.visits = []  # (hora, visitante, dono, minerações)

    def occupied(self, v, hour):
        return v.occupant >= 0 and hour < v.last_mined + self.vacancy

    def left(self, v, hour):
        if self.occupied(v, hour):
            return v.remaining
        start = v.updated if v.occupant < 0 else v.last_mined + self.vacancy
        return min(v.capacity, v.remaining + max(0.0, hour - start) * v.capacity / self.recovery_hours)

    def release(self, v, hour):
        v.remaining = self.left(v, hour)
        v.updated, v.occupant = hour, -1

    def available(self, i, hour):
        for o, p in enumerate(self.players):
            for m in p.mines:
                if (o, m.number) not in self.veins:
                    size = self.cfg.vein_sizes[self.level if o in self.deep else 0]
                    self.veins[o, m.number] = Vein(o, m, size, size, hour)
        return [v for v in self.veins.values() if v.owner != i and not self.occupied(v, hour) and self.left(v, hour) >= v.capacity * self.reopen]

    def mine(self, i, hour):
        """O mine_active do jogador i: gasta a energia no veio, procurando outro quando acaba ou quando o atual não é do tipo que ele prefere."""
        p, wants_gem = self.players[i], self.strategies[i].gems
        likes = lambda ore: (ore != 'Quartz') == wants_gem
        while (n := math.floor(p.energy)) > 0:
            v = self.current.get(i)
            if v and not (v.occupant == i and self.occupied(v, hour)):
                v = self.current[i] = None
            if not v or not likes(v.ore):
                options = self.available(i, hour)
                good = [o for o in options if likes(o.mine.production)]
                if good or (options and not v):
                    best = max(good or options, key=lambda o: self.left(o, hour))
                    if v:
                        self.release(v, hour)
                    self.release(best, hour)
                    best.occupant, best.ore, best.last_mined = i, best.mine.production, hour
                    v = self.current[i] = best
                    self.stats.append((hour, i, 'troca', 1))
            if not v:
                dig(self.cfg, p, self.abandoned, n)
                self.stats.append((hour, i, 'abandonada', n))
                continue
            n = min(n, math.floor(v.remaining))
            dig(self.cfg, p, v.ore, n)
            self.stats.append((hour, i, 'veio', n))
            self.visits.append((hour, i, v.owner, n))
            if self.fee:
                self.pay(p, self.players[v.owner], v.ore, n * self.fee)
            v.remaining -= n; v.last_mined = hour
            if v.remaining < 1:
                self.release(v, hour)


    def pay(self, visitor, owner, ore, amount):
        """A taxa sai do minério base (n), e não do extra do drop duplo. O XP não muda."""
        q, g, _ = self.cfg.expected_per_roll(ore)
        for p, sign in ((visitor, -1), (owner, 1)):
            p.quartz += sign * amount * q; p.gross_quartz += sign * amount * q
            add_gems(p, ore, sign * amount * g)


def simulate_world(cfg, count, days, seed, veins=True, fee=0, deep=0.0, level=0):
    """Todos começam juntos; o horário e a ordem das visitas são sorteados. Devolve visitas/dia, prefere gema, níveis por dia, o mundo e a oferta média."""
    rnd = random.Random(seed)
    visits, total = [], 0.0
    for v, share in VISIT_MIX:
        total += share
        visits += [v] * (round(total * count) - len(visits))
    gems = [i % 3 != 0 for i in range(count)]  # dois terços preferem gema
    strategies = [Strategy('', visits[i], gems=gems[i]) for i in range(count)]
    players = [Player(mines=[Mine(1, capacity=cfg.mines[1]['CartCapacity'])]) for _ in range(count)]
    owners = random.Random(seed + 1000).sample(range(count), round(deep * count))  # quem amplia, sem mexer no sorteio das visitas
    world = VeinWorld(cfg, players, strategies, fee, owners, level)
    gaps = [round(24 / v) for v in visits]
    first = [rnd.randrange(min(24, g)) for g in gaps]
    levels, supply = [], []
    for hour in range(days * 24):
        for p in players:
            p.energy = min(cfg.max_energy + p.skills['MaxEnergy'] * cfg.energy_skill_points, p.energy + cfg.energy_per_hour)
        now = [i for i in range(count) if hour >= first[i] and (hour - first[i]) % gaps[i] == 0]
        rnd.shuffle(now)
        for i in now:
            visit(cfg, players[i], strategies[i], hour, (lambda c, p, s, i=i, h=hour: world.mine(i, h)) if veins else mine_active)
        if hour % 24 == 23:
            levels.append([cfg.level_for_xp(p.xp) for p in players])
            if veins:
                supply.append(len(world.available(-1, hour)) / count)
    return visits, gems, levels, world, sum(supply) / len(supply) if supply else 0


def report_veins(cfg, md, days=60, runs=5):
    if not cfg.veins:
        return
    title = f'6. Veios: vários jogadores ao mesmo tempo ({days} dias)'
    print(f'\n## {title}\n' if md else f'\n=== {title} ===')
    print('Visitas: 20% 4x por dia, 50% 1x e 30% a cada 2 dias; dois terços preferem gema (e trocam de mina quando surge uma). Todos começam juntos. '
          f'Média de {runs} sorteios de horário.\n')
    rows = []
    for count in (1, 2, 3, 5, 10, 30):
        week, after, supply = [0, 0], [0, 0], 0
        for seed in range(runs):
            _, _, _, world, s = simulate_world(cfg, count, days, seed)
            supply += s / runs
            for hour, _, event, n in world.stats:
                if event != 'troca':
                    part = week if hour < 168 else after
                    part[0] += n if event == 'abandonada' else 0
                    part[1] += n
        rows.append([count, f'{week[0] / week[1]:.0%}', f'{after[0] / after[1]:.0%}', f'{supply:.1f}'])
    print(table(rows, ['jogadores', 'energia na mina abandonada, 1ª semana', 'depois', 'minas prontas no servidor, por jogador'], md))

    count = 30
    before = [simulate_world(cfg, count, days, seed, veins=False) for seed in range(runs)]
    after = [simulate_world(cfg, count, days, seed) for seed in range(runs)]
    marks = [3, 7, 14, 30, days]
    print(f'\nNível com {count} jogadores (antes → com veios) e trocas de mina por semana:\n')
    rows = []
    for v, _ in VISIT_MIX:
        for gem in (False, True):
            def level(results, day):
                values = [lv[day - 1][i] for vis, g, lv, _, _ in results for i in range(count) if vis[i] == v and g[i] == gem]
                return sum(values) / len(values)
            who = [(w, i) for vis, g, _, w, _ in after for i in range(count) if vis[i] == v and g[i] == gem]
            swaps = sum(sum(1 for _, p, e, _ in w.stats if p == i and e == 'troca') for w, i in who) / len(who) / days * 7
            rows.append([f'{v:g}', 'gema' if gem else 'quartzo'] + [f'{level(before, d):.0f} → {level(after, d):.0f}' for d in marks] + [f'{swaps:.1f}'])
    print(table(rows, ['visitas/dia', 'prefere'] + [f'dia {d}' for d in marks] + ['trocas por semana'], md))


def _world_flows(args):
    """Uma simulação, resumida a partir de start: por jogador e dia, o que saiu das minas dele e o que ele minerou nas dos outros; e as trocas."""
    cfg, count, days, seed, start, fee, deep, level = args
    visits, _, levels, world, _ = simulate_world(cfg, count, days, seed, fee=fee, deep=deep, level=level)
    span, out, own = days - start, [0.0] * count, [0.0] * count
    for hour, visitor, owner, n in world.visits:
        if hour >= start * 24:
            out[owner] += n / span
            own[visitor] += n / span
    swaps = sum(1 for hour, _, event, _ in world.stats if event == 'troca' and hour >= start * 24) / count / span * 7
    return visits, world.deep, out, own, swaps, levels[-1]


def report_vein_fee(cfg, md, days=60, runs=6, count=30, start=20):
    if not cfg.veins:
        return
    title = f'7. Taxa e ampliação do veio ({count} jogadores, do dia {start + 1} ao {days})'
    print(f'\n## {title}\n' if md else f'\n=== {title} ===')
    top, fee = len(cfg.vein_sizes) - 1, cfg.veins['MaxFeePercent']
    scenarios = [(0, 0.0, 0), (fee, 0.0, 0)] + [(0, 0.3, n) for n in range(1, top + 1)] + [(0, 1.0, top)]
    jobs = [(cfg, count, days, seed, start, *s) for s in scenarios for seed in range(runs)]
    with ProcessPoolExecutor(max_workers=min(6, os.cpu_count() or 1)) as pool:
        flat = list(pool.map(_world_flows, jobs))
    results = [flat[i * runs:(i + 1) * runs] for i in range(len(scenarios))]
    mean = lambda values: sum(values) / len(values) if values else 0.0

    print(f'Todos cobrando {fee}%, em minérios por jogador e por dia. Média de {runs} sorteios de horário.\n')
    rows = []
    for v, _ in VISIT_MIX:
        def per_day(result, k):
            return mean([r[k][i] for r in result for i in range(count) if r[0][i] == v])
        got, paid = per_day(results[1], 2) * fee / 100, per_day(results[1], 3) * fee / 100
        rows.append([f'{v:g}', f'{got:.0f}', f'{paid:.0f}', f'{got - paid:+.0f}', f'{per_day(results[0], 5):.0f} → {per_day(results[1], 5):.0f}'])
    print(table(rows, ['visitas/dia', 'recebe', 'paga', 'saldo', f'nível no dia {days} (sem taxa → com taxa)'], md))

    print('\nMinerado por dia nas minas de cada dono (todas juntas), sem taxa:\n')
    rows = []
    for (_, share, level), result in zip(scenarios, results):
        if (_, share, level) == scenarios[1]:
            continue
        groups = [mean([r[2][i] for r in result for i in range(count) if (i in r[1]) == deep]) for deep in (True, False)]
        rows.append([f'{share:.0%}', cfg.vein_sizes[level], f'{groups[0]:.0f}' if share else '-', f'{groups[1]:.0f}' if share < 1 else '-', f'{mean([r[4] for r in result]):.1f}'])
    print(table(rows, ['jogadores que ampliam', 'tamanho', 'nas de quem ampliou', 'nas dos outros', 'trocas por semana, por jogador'], md))


# ----------------------------------------------------------------------------- relatórios
def table(rows, headers, md):
    widths = [max(len(str(r[i])) for r in [headers] + rows) for i in range(len(headers))]
    if md:
        out = ['| ' + ' | '.join(str(h) for h in headers) + ' |', '|' + '|'.join('---' for _ in headers) + '|']
        out += ['| ' + ' | '.join(str(c) for c in r) + ' |' for r in rows]
    else:
        out = ['  '.join(str(h).ljust(w) for h, w in zip(headers, widths)), '  '.join('-' * w for w in widths)]
        out += ['  '.join(str(c).ljust(w) for c, w in zip(r, widths)) for r in rows]
    return '\n'.join(out)


def fmt(x):
    return f'{x:,.0f}'.replace(',', '.')


def report_static(cfg, md):
    print('\n## 1. Renda por mina e por dia (valores esperados)\n' if md else '\n=== 1. Renda por mina e por dia ===')
    rows = []
    for visits in (2, 4, 6, 1, 0.5):
        gap = 24 / visits
        for level in range(0, cfg.cart_max_level + 1):
            cap = 100 if level == 0 else cfg.cart_upgrades[level - 1]['Capacity']
            if level in (0, cfg.cart_max_level) or visits in (4, 1, 0.5):
                per_collect = min(cap, cfg.mines[1]['OresPerMinute'] * 60 * gap)
                rows.append([visits, level, cap, f'{gap:.0f} h', f'{per_collect:.0f}', fmt(per_collect * visits)])
    print(table(rows, ['visitas/dia', 'nível do vagonete', 'capacidade', 'entre visitas', 'minérios por coleta', 'minérios por dia (1 mina)'], md))
    print('\nObservação: com poucas visitas, o vagonete (não a energia) limita a renda; ampliar o vagonete só rende para quem visita pouco.')
    q, g, _ = cfg.expected_per_roll('Sapphire')
    print(f'\nMina em gema: por minério, {g:.0%} de gema e {q:.0%} de quartzo (a mina de quartzo dá 100% de quartzo). '
          f'Ao trocar uma mina para gema, a renda de quartzo dela cai {1 - q:.0%}.')
    print(f'Energia: {cfg.max_energy} pontos, {cfg.energy_per_hour:.2f} por hora = {cfg.energy_per_hour * 24:.0f} minerações ativas por dia (se todas forem gastas).')


def report_timeline(cfg, days, md):
    print(f'\n## 2. Linha do tempo de um jogador ({days} dias)\n' if md else f'\n=== 2. Linha do tempo ({days} dias) ===')
    strategies = [
        Strategy('só quartzo, 4 visitas/dia', 4, gems=False),
        Strategy('só quartzo, 2 visitas/dia', 2, gems=False),
        Strategy('gemas em todas as minas 2+ (ativa na gema), lapida, 4 visitas/dia', 4, gems=True, craft=True),
        Strategy('mista: gemas só nas minas 2 e 3 (ativa no quartzo), lapida, 4 visitas/dia', 4, gems=True, craft=True, gem_mines=(2, 3), active_on_gem=False),
        Strategy('mista: gemas só nas minas 2 e 3 (ativa no quartzo), lapida, 2 visitas/dia', 2, gems=True, craft=True, gem_mines=(2, 3), active_on_gem=False),
        Strategy('só quartzo, 1 visita/dia', 1, gems=False),
        Strategy('só quartzo, 1 visita a cada 2 dias', 0.5, gems=False),
        Strategy('mista: gemas só nas minas 2 e 3 (ativa no quartzo), lapida, 1 visita/dia', 1, gems=True, craft=True, gem_mines=(2, 3), active_on_gem=False),
        Strategy('mista: gemas só nas minas 2 e 3 (ativa no quartzo), lapida, 1 visita a cada 2 dias', 0.5, gems=True, craft=True, gem_mines=(2, 3), active_on_gem=False),
    ]
    marks = [1, 3, 7, 14, 30, 60, days]
    results = []
    for s in strategies:
        p, tl = simulate(cfg, s, days)
        print(f'\n### {s.name}\n' if md else f'\n--- {s.name} ---')
        rows = []
        for d in marks:
            t = tl[d - 1]
            avg7 = tl[max(0, d - 7):d]
            inc = sum(x['income_q'] for x in avg7) / len(avg7)
            gem = sum(x['income_gems'] for x in avg7) / len(avg7)
            rows.append([d, t['level'], t['mines'], ''.join(map(str, t['carts'])) or '-', ''.join(t['prod']), fmt(t['quartz']),
                         fmt(inc), fmt(gem), f"{fmt(t['raw'])}/{fmt(t['polished'])}/{fmt(t['faceted'])}"])
        print(table(rows, ['dia', 'nível', 'minas', 'vagonetes', 'produção', 'quartzo guardado', 'quartzo/dia (média 7d)', 'gemas brutas/dia', 'gemas bruta/polida/facetada'], md))
        if p.log:
            ev = sorted(p.log.items(), key=lambda kv: kv[1])
            print('\nMarcos (dia em que acontece): ' + '; '.join(f'{k}: dia {int(v // 24) + 1}' for k, v in ev))
        last7 = tl[-7:]
        results.append((s, sum(x['income_q'] for x in last7) / 7, sum(x['income_gems'] for x in last7) / 7, p))
    return results


def report_potions(cfg, days, md):
    print('\n## 4. Poções: com e sem, por perfil\n' if md else '\n=== 4. Poções ===')
    rows = []
    for visits, profile in ((4, '4x por dia'), (1, 'diário'), (0.5, 'a cada 2 dias')):
        for on_gem in (False, True):
            base = None
            for potion in ('', 'Mining', 'Ancestral'):
                s = Strategy('', visits, gems=True, craft=True, gem_mines=(2, 3, 4), active_on_gem=on_gem, potion=potion)
                p, tl = simulate(cfg, s, days)
                quartz = sum(t['income_q'] for t in tl[-14:]) / 14
                base = base or (quartz, p.xp)
                rows.append([profile, 'gema' if on_gem else 'quartzo', potion or '-', *(tl[d - 1]['level'] for d in (14, 30, 60, days)),
                             f'{p.xp / base[1] - 1:+.0%}', fmt(quartz), f'{quartz / base[0] - 1:+.0%}', p.potions_used, fmt(tl[-1]['raw'])])
    print(table(rows, ['perfil', 'ativa em', 'poção', 'nível d14', 'd30', 'd60', f'd{days}', 'XP total', 'quartzo/dia', 'dif.', 'poções usadas', 'gemas brutas no fim'], md))
    print('\nMinas 2, 3 e 4 em Safira, Rubi e Esmeralda. O Elixir supõe ametista sempre disponível: é o teto, não o esperado.')


def report_collection(cfg, days, md):
    print('\n## 5. Coleção: com e sem as recompensas, por perfil\n' if md else '\n=== 5. Coleção ===')
    stages = cfg.collection['Stages']
    n = len(GEMS)
    paid_q = n * sum(r['Quartz'] for r in stages); paid_xp = n * sum(r['Xp'] for r in stages)
    rows = []
    for visits, profile in ((4, '4x por dia'), (1, 'diário'), (0.5, 'a cada 2 dias')):
        base = None
        for pay in (False, True):
            s = Strategy('', visits, gems=True, craft=True, gem_mines=(2, 3, 4), active_on_gem=False, collect=True, collection_pay=pay)
            p, tl = simulate(cfg, s, days)
            income = sum(t['income_q'] for t in tl[-14:]) / 14
            total = p.gross_quartz + p.collection_quartz
            base = base or (p.gross_quartz, p.xp)
            day = lambda key: f"{p.log[key] // 24 + 1:.0f}" if key in p.log else '-'
            rows.append([profile, 'sim' if pay else 'não', *(tl[d - 1]['level'] for d in (7, 14, 30, 60, days)), f'{p.xp / base[1] - 1:+.0%}',
                         f'{total / base[0] - 1:+.1%}', len(p.cards), day('primeira facetada'), day('9 cartas'), day('vagonete nível 3'), fmt(income)])
    print(table(rows, ['perfil', 'recompensas', 'nível d7', 'd14', 'd30', 'd60', f'd{days}', 'XP total', 'quartzo total', 'cartas (de 9)', '1ª facetada (dia)', '9 cartas (dia)', 'vagonete 3 (dia)', 'quartzo/dia no fim'], md))
    cards = len([o for o in cfg.attack if o != 'Quartz'])
    full_q = cards * sum(r['Quartz'] for r in stages); full_xp = cards * sum(r['Xp'] for r in stages)
    print(f'\nPago nas 9 cartas das minas: {fmt(paid_q)} quartzos e {fmt(paid_xp)} XP. Com os exclusivos dos depósitos ({cards * len(stages)} acabamentos): '
          f'{fmt(full_q)} quartzos e {fmt(full_xp)} XP, uma vez só. Os exclusivos ficam fora da linha do tempo (dependem dos depósitos).')


def faceted_unit(cfg):
    """Gemas brutas e quartzo gastos para 1 facetada (3 polidas + os custos de quartzo das duas receitas)."""
    pol, fac = cfg.workshop['Polished'], cfg.workshop['Faceted']
    polished = fac['InputQuantity']
    raw = polished * pol['InputQuantity']
    quartz = polished * sum(c['Quantity'] for c in pol['Cost']) + sum(c['Quantity'] for c in fac['Cost'])
    return raw, quartz


def report_capacity(cfg, results, md):
    print('\n## 2b. Quanto de ataque o jogador consegue produzir por dia (regime estável)\n' if md else '\n=== 2b. Capacidade de ataque por dia (regime estavel) ===')
    raw_u, q_u = faceted_unit(cfg)
    atk = cfg.attack['Ruby']['Faceted']
    print(f'1 facetada = {raw_u} gemas brutas + {q_u} quartzos = {atk} pontos de ataque '
          f'({raw_u / atk:.2f} brutas e {q_u / atk:.1f} quartzos por ponto, com Rubi, o atacante). Usa a renda média dos últimos 7 dias, depois de todas as compras estruturais.')
    rows = []
    for s, q_day, g_day, p in results:
        by_q = q_day / (q_u / atk)
        by_g = g_day / (raw_u / atk)
        cap = min(by_q, by_g)
        limit = 'quartzo' if by_q < by_g else 'gemas brutas'
        rows.append([s.name, fmt(q_day), fmt(g_day), f'{cap:.0f}', limit,
                     f'{200 / cap:.1f}' if cap else '-', f'{400 / cap:.1f}' if cap else '-', f'{800 / cap:.1f}' if cap else '-'])
    print(table(rows, ['estratégia', 'quartzo/dia', 'gemas brutas/dia', 'pontos de ataque/dia', 'limitado por',
                       'dias p/ defesa 200 (neutro)', 'defesa 400', 'defesa 800'], md))
    print('\nLeitura: o que limita o ataque é o quartzo da lapidação (700 por facetada), não as gemas brutas, que sobram. '
          'Por isso o jogador que converte todas as minas em gema fica pobre em quartzo; a estratégia mista rende mais ataque.')


def ammo_cost(cfg, defense, mult, raw_value, ore='Ruby'):
    """Custo, em quartzo-equivalente, de quebrar `defense` pontos usando só facetadas ou só polidas, com o multiplicador elemental."""
    out = {}
    for stage, label in (('Faceted', 'facetadas'), ('Polished', 'polidas')):
        atk = cfg.attack[ore][stage]
        units = math.ceil(defense / (atk * mult))
        w = cfg.workshop
        if stage == 'Polished':
            raw, q = units * w['Polished']['InputQuantity'], units * sum(c['Quantity'] for c in w['Polished']['Cost'])
        else:
            pol = units * w['Faceted']['InputQuantity']
            raw = pol * w['Polished']['InputQuantity']
            q = pol * sum(c['Quantity'] for c in w['Polished']['Cost']) + units * sum(c['Quantity'] for c in w['Faceted']['Cost'])
        out[label] = (units, raw, q, q + raw * raw_value)
    return out


def report_deposits(cfg, md, raw_value, explore_max, explore_hours_per_point, amethyst_value):
    print('\n## 3. Depósitos (análise paramétrica sobre o balanceamento real)\n' if md else '\n=== 3. Depósitos (parametrico) ===')
    print(f'Valor de referência de 1 gema bruta: {raw_value} quartzos (hipótese; o mercado não existe). Munição de ataque: Rubi (polida {cfg.attack["Ruby"]["Polished"]}, '
          f'facetada {cfg.attack["Ruby"]["Faceted"]}); vantagem x{cfg.advantage}, desvantagem x{cfg.disadvantage} (da matriz de efetividade).')
    print('\n### 3.1 Custo para quebrar a defesa (quartzo-equivalente), com facetadas\n' if md else '\n-- 3.1 Custo para quebrar a defesa (so facetadas) --')
    rows = []
    for d in (100, 200, 400, 800, 1600):
        row = [d]
        for mult in (cfg.advantage, 1.0, cfg.disadvantage):
            u, raw, q, tot = ammo_cost(cfg, d, mult, raw_value)['facetadas']
            row.append(f'{u} fac. = {fmt(q)} q + {fmt(raw)} brutas ({fmt(tot)} eq.)')
        rows.append(row)
    print(table(rows, ['defesa (pontos)', 'com vantagem x1,5', 'neutro x1', 'com desvantagem x0,75'], md))

    print('\n### 3.2 Estoque e energia de exploração\n' if md else '\n-- 3.2 Estoque e energia de exploracao --')
    per_day = 24 / explore_hours_per_point
    print(f'Energia de exploração: máximo {explore_max}, 1 ponto a cada {explore_hours_per_point * 60:.0f} min = {per_day:.0f} pontos por dia '
          f'(enche em {explore_max * explore_hours_per_point:.0f} h). Supondo 1 ametista por ponto.')
    rows = []
    for days_of_stock in (2, 4, 8, 16):
        stock = days_of_stock * per_day
        row = [f'{days_of_stock} dias de energia = {fmt(stock)} ametistas']
        for d in (200, 400, 800):
            _, _, _, tot = ammo_cost(cfg, d, cfg.advantage, raw_value)['facetadas']
            row.append(f'{tot / stock:,.1f}'.replace(',', '.'))
        rows.append(row)
    print(table(rows, ['estoque', 'valor mínimo da ametista (quartzo-eq. por unidade) para defesa 200', 'defesa 400', 'defesa 800'], md))
    print('\nLeitura: o "valor mínimo" é quanto cada ametista precisa valer para o depósito empatar com o custo da munição (com vantagem elemental). '
          'Se a ametista valer menos que isso, ninguém compensa abrir o depósito.')
    report_counterattack(cfg, md, raw_value, amethyst_value)
    report_tier_counterattack(cfg, md, raw_value, amethyst_value, explore_max)
    report_loop_closure(cfg, md, raw_value, amethyst_value, 24 / explore_hours_per_point)


def tier_of(cfg, number):
    return next(t for t in cfg.tiers if t['Tier'] == number)


def stock_of(cfg, ore):
    d = cfg.deposit_ores[ore]
    return max(1, round(tier_of(cfg, d['Tier'])['Defense'] * cfg.prize_per_defense / d['Value']))


def facet_cost_qeq(cfg, raw_value):
    pol, fac = cfg.workshop['Polished'], cfg.workshop['Faceted']
    pol_q = sum(c['Quantity'] for c in pol['Cost'])
    return fac['InputQuantity'] * pol['InputQuantity'] * raw_value + fac['InputQuantity'] * pol_q + sum(c['Quantity'] for c in fac['Cost'])


def report_loop_closure(cfg, md, raw_value, amethyst_value, explore_per_day):
    if not cfg.deposit_ores:
        return
    print('\n### 3.5 Fechamento do ciclo por minério: o prêmio da extração paga a munição?\n' if md else '\n-- 3.5 Fechamento do ciclo por minério --')
    print(f'A defesa vem da raridade do minério; o estoque (em unidades) = defesa x {cfg.prize_per_defense:g} / valor do minério, então o prêmio em quartzo-equivalente é o mesmo por ponto de defesa. '
          f'Cada ponto de energia de exploração rende as unidades por energia do minério (o prêmio por energia fica parecido). Custo = atacar com facetadas de Rubi '
          f'(elemento neutro, x1; com vantagem x{cfg.advantage:g}) mais o contra-ataque (o mais barato entre defender com ametista facetada e tomar o dano na energia, a ~{amethyst_value:g} q-eq. por ponto). Dias = pontos de energia / ({explore_per_day:.0f} por dia, se usar tudo).')
    fac_cost = facet_cost_qeq(cfg, raw_value)
    rows = []
    ratios = []
    for ore, d in cfg.deposit_ores.items():
        tier = tier_of(cfg, d['Tier'])
        defense = tier['Defense']
        stock = stock_of(cfg, ore)
        points = math.ceil(stock / d['UnitsPerEnergy'])
        reward = stock * d['Value']
        counter = defense * tier['CounterRatio']
        # o jogador escolhe o mais barato: defender com ametista facetada ou tomar o dano na energia de exploração
        def_cost = min(math.ceil(counter / cfg.defense['Amethyst']['Faceted']) * fac_cost, math.ceil(counter * cfg.epc) * amethyst_value)
        row = [ore, tier['Name'], defense, fmt(stock), d['UnitsPerEnergy'], fmt(points), f'{points / explore_per_day:.1f}', fmt(reward)]
        max_bonus = 1 + cfg.gem_attack_max * cfg.gem_attack_per_level  # skill GemAttack no nível máximo
        for mult in (1.0, cfg.advantage, max_bonus, cfg.advantage * max_bonus):
            attack = ammo_cost(cfg, defense, mult, raw_value)['facetadas'][3]
            ratios.append(reward / (attack + def_cost))
            row.append(f'{reward / (attack + def_cost):.2f}x')
        row.append(f'{d["UnitsPerEnergy"] * d["Value"]:.0f}')
        rows.append(row)
    print(table(rows, ['minério', 'faixa', 'defesa', 'estoque (unid.)', 'unid. por energia', 'pontos de energia p/ esgotar', 'dias (72/dia)', 'prêmio (q-eq.)',
                       'prêmio / custo (neutro)', 'prêmio / custo (vantagem)', 'neutro, GemAttack máx.', 'vantagem, GemAttack máx.', 'q-eq. por ponto de energia'], md))
    if min(ratios) >= 1:
        verdict = f'o prêmio paga o custo em todas as combinações (de {min(ratios):.2f}x a {max(ratios):.2f}x).'
    elif max(ratios) < 1:
        verdict = f'**o prêmio NÃO paga o custo em nenhuma combinação** (de {min(ratios):.2f}x a {max(ratios):.2f}x).'
    else:
        verdict = f'o prêmio paga o custo só em parte das combinações (de {min(ratios):.2f}x a {max(ratios):.2f}x); sem vantagem elemental alguns depósitos dão prejuízo.'
    print(f'\nLeitura: {verdict} O ajuste é só configuração (`Deposits.PrizePerDefense`, defesas das faixas, `Value` e `UnitsPerEnergy` dos minérios).')


def report_tier_counterattack(cfg, md, raw_value, amethyst_value, explore_max):
    if not cfg.tiers:
        return
    print('\n### 3.4 Contra-ataque por raridade: quebrar a defesa inteira de uma vez\n' if md else '\n-- 3.4 Contra-ataque por raridade --')
    print(f'O depósito contra-ataca com (dano efetivo x razão da faixa) pontos; o que as gemas defensoras não absorvem tira {cfg.epc:g} de energia de exploração '
          f'por ponto (barra de {explore_max}). A gema defensora absorve defesa / multiplicador (aqui, elemento neutro, x1). '
          f'Um ponto de energia vale ~{amethyst_value:g} quartzos-equivalentes (hipótese).')
    fac_cost = facet_cost_qeq(cfg, raw_value)
    rows = []
    for t in cfg.tiers:
        defense = t['Defense']
        counter = defense * t['CounterRatio']
        energy = math.ceil(counter * cfg.epc)
        attack_cost = ammo_cost(cfg, defense, 1.0, raw_value)['facetadas'][3]
        for ore in ('Sapphire', 'Amethyst'):
            per_unit = cfg.defense[ore]['Faceted']
            units = math.ceil(counter / per_unit)
            def_cost = units * fac_cost
            rows.append([f"{t['Tier']} {t['Name']}", defense, f"{t['CounterRatio'] * 100:g}%", f'{counter:.1f}', f'{energy} ({energy / explore_max:.2f} barras)',
                         f'{ore} facetada x{units}', fmt(def_cost), fmt(energy * amethyst_value), f'{def_cost / attack_cost * 100:.0f}%'])
    print(table(rows, ['faixa', 'defesa', 'razão', 'contra-ataque total', 'energia se ninguém defender', 'defesa necessária',
                       'custo da defesa (q-eq.)', 'a energia equivale a (q-eq.)', 'custo da defesa / custo de atacar'], md))
    print('\nLeitura: a faixa mais fácil cabe na barra de exploração (nem precisa de defesa); as mais raras custam mais energia do que a barra comporta, '
          'então o jogador defende com gemas ou divide o ataque em vários dias.')


def report_counterattack(cfg, md, raw_value, amethyst_value):
    print('\n### 3.3 Contra-ataque: defender com gemas ou tomar o dano na energia?\n' if md else '\n-- 3.3 Contra-ataque: defender ou tomar na energia --')
    pol, fac = cfg.workshop['Polished'], cfg.workshop['Faceted']
    pol_q = sum(c['Quantity'] for c in pol['Cost'])
    pol_cost = pol['InputQuantity'] * raw_value + pol_q
    fac_q = fac['InputQuantity'] * pol_q + sum(c['Quantity'] for c in fac['Cost'])
    fac_cost = fac['InputQuantity'] * pol['InputQuantity'] * raw_value + fac_q
    print(f'Custo de 1 gema lapidada (quartzo-equivalente, bruta a {raw_value}): polida {pol_cost:.0f}, facetada {fac_cost:.0f}. '
          f'Um ponto de energia de exploração vale ~{amethyst_value} (1 ametista de extração perdida; hipótese).')
    rows = []
    ks = []
    for ore in ('Sapphire', 'Emerald', 'Ruby', 'Amethyst'):
        for stage, cost in (('Polished', pol_cost), ('Faceted', fac_cost)):
            d = cfg.defense[ore][stage]
            per_point = cost / d
            k = per_point / amethyst_value
            ks.append(k)
            rows.append([ore, 'polida' if stage == 'Polished' else 'facetada', d, f'{cost:.0f}', f'{per_point:.1f}', f'{k:.1f}'])
    print(table(rows, ['gema', 'estágio', 'defesa', 'custo da gema', 'custo por ponto de defesa', 'energia por ponto de contra-ataque para empatar'], md))
    print(f'\nLeitura: se cada ponto de contra-ataque não absorvido custar menos energia que a coluna da direita, é mais barato tomar o dano que se defender '
          f'(ninguém usa defesa). Com defesa ~{min(ks):.1f} a {max(ks):.1f} de energia por ponto, uma conversão de ~{(min(ks) + max(ks)) / 2:.0f} por ponto '
          f'deixa as duas opções equivalentes na média.')


PROFILES = [('assíduo (4x por dia)', 6), ('diário (1x por dia)', 24), ('a cada 2 dias', 48)]


def report_visit_profiles(cfg, md, explore_options, explore_minutes_per_point, raw_value, amethyst_value):
    """Seção 3.6: o que muda por perfil de visita (a maioria dos jogadores é diária ou de 2 em 2 dias)."""
    print('\n### 3.6 Perfis de visita: vagonete, energia normal e energia de exploração\n' if md else '\n-- 3.6 Perfis de visita --')
    print('O jogador gasta **toda** a energia (normal e de exploração) em cada visita. O assíduo visita a cada 6 h; o diário, a cada 24 h; o casual, a cada 48 h. '
          'A barra enche até o teto e o que passa dele se perde.')

    rate = cfg.mines[1]['OresPerMinute'] * 60  # minérios por hora de uma mina
    print('\n**Retorno de cada upgrade do vagonete, por perfil** (mina de quartzo; ganho marginal em minérios por dia sobre o nível anterior; retorno = custo ÷ ganho, em dias):\n' if md else '\nRetorno do vagonete:')
    rows = []
    caps = [100] + [u['Capacity'] for u in cfg.cart_upgrades]
    for level in range(1, cfg.cart_max_level + 1):
        cost = sum(c['Quantity'] for c in cfg.cart_upgrades[level - 1]['Cost'])
        row = [level, caps[level], fmt(cost)]
        for _, gap in PROFILES:
            def per_day(cap, g=gap):
                return min(cap, rate * g) * 24 / g
            gain = per_day(caps[level]) - per_day(caps[level - 1])
            row.append(f'+{gain:.0f}/dia' + (f' ({cost / gain:.0f} d)' if gain > 0 else ' (nenhum)'))
        rows.append(row)
    print(table(rows, ['nível', 'capacidade', 'custo (quartzo)'] + [n for n, _ in PROFILES], md))
    print('\nLeitura: para o diário o nível 4 é o último que rende (o vagonete já enche em ~24 h); os níveis 5 a 7 só ajudam quem passa mais de 1 dia fora (o casual). '
          'Para o casual todos os níveis rendem, mas o retorno é lento.')

    print('\n**Energia normal (mineração ativa) por perfil** (teto e ritmo da configuração, sem a skill MaxEnergy):\n' if md else '\nEnergia normal:')
    rows = []
    for name, gap in PROFILES:
        per_visit = min(cfg.max_energy, gap * cfg.energy_per_hour)
        rows.append([name, f'{per_visit:.0f}', f'{per_visit * 24 / gap:.0f}'])
    print(table(rows, ['perfil', 'minerações ativas por visita', 'por dia'], md))
    print('\nLeitura: a mineração ativa rende 1 minério por ponto. Para o diário são ~100 por dia, contra ~475 do vagonete de UMA mina: o vagonete pesa muito mais que a energia normal para quem visita pouco.')

    per_hour = 60 / explore_minutes_per_point
    ores = list(cfg.deposit_ores)
    print('\n**Energia de exploração: dias para esgotar um depósito inteiro, por minério** (pontos de energia = estoque / unidades por ponto; 1 ponto a cada ' + f'{explore_minutes_per_point:g} min):\n' if md else '\nExtracao por perfil:')
    rows = []
    for mx in explore_options:
        for name, gap in PROFILES:
            per_visit = min(mx, gap * per_hour)
            per_day = per_visit * 24 / gap
            row = [mx, name, f'{per_visit:.0f}', f'{per_day:.0f}']
            for ore in ores:
                points = math.ceil(stock_of(cfg, ore) / cfg.deposit_ores[ore]['UnitsPerEnergy'])
                row.append(f'{points / per_day:.1f}')
            rows.append(row)
    print(table(rows, ['teto da barra', 'perfil', 'pontos por visita', 'por dia'] + [f'dias p/ {ore} (faixa {cfg.deposit_ores[ore]["Tier"]})' for ore in ores], md))

    print('\n**Contra-ataque sem defesa, em barras de exploração** (quebrar a defesa inteira de uma vez, sem gemas defensoras):\n' if md else '\nContra-ataque em barras:')
    rows = []
    for t in cfg.tiers:
        energy = math.ceil(t['Defense'] * t['CounterRatio'] * cfg.epc)
        rows.append([f"{t['Tier']} {t['Name']}", energy] + [f'{energy / mx:.2f}' for mx in explore_options])
    print(table(rows, ['faixa', 'energia perdida'] + [f'barras com teto {mx}' for mx in explore_options], md))
    print('\nLeitura: o teto da barra decide quanto o jogador extrai por visita. Com 30, o diário extrai 30 por dia; com 72 (um dia cheio de regeneração) aproveita tudo o que acumulou. '
          'O contra-ataque da faixa leve passa a caber folgado na barra maior.')


def day_reaching(tl, level):
    return next((t['day'] for t in tl if t['level'] >= level), None)


def report_unlocks(cfg, days, md, raw_value):
    """Seção 3.7: quando cada perfil libera a oficina e os depósitos (nível do jogador) e quanto custa o primeiro depósito."""
    print('\n### 3.7 Desbloqueio por nível e o primeiro depósito (início do jogo)\n' if md else '\n-- 3.7 Desbloqueio e primeiro depósito --')
    print('A oficina e a skill de depósitos exigem um nível mínimo do jogador (`SkillRequirements`), para o jogador montar a renda de quartzo antes de gastar em munição. '
          'Perfil "misto" (gemas só nas minas 2 e 3), o que mais se parece com um jogador que lapida.')
    profiles = [('assíduo (4x por dia)', 4), ('diário (1x por dia)', 1), ('a cada 2 dias', 0.5)]
    runs = []
    for name, visits in profiles:
        strategy = Strategy(name, visits, gems=True, craft=True, gem_mines=(2, 3), active_on_gem=False)
        _, tl = simulate(cfg, strategy, days)
        runs.append((name, tl))

    reqs = sorted(cfg.skill_requirements, key=lambda r: (r['MinPlayerLevel'], r['Skill'], r['Level']))
    rows = []
    for r in reqs:
        label = f"{r['Skill']} nível {r['Level']}" + (f" (exige {r['RequiresSkill']} {r['RequiresSkillLevel']})" if r.get('RequiresSkill') else '')
        row = [label, r['MinPlayerLevel']]
        for _, tl in runs:
            d = day_reaching(tl, r['MinPlayerLevel'])
            row.append(f'dia {d}' if d else f'depois do dia {days}')
        rows.append(row)
    print(table(rows, ['skill e nível', 'nível do jogador'] + [name for name, _ in runs], md))

    total_points = (cfg.slots_max + cfg.dd_max + cfg.cart_max_level + cfg.workshop_max_level + cfg.gem_attack_max + cfg.energy_skill_max + cfg.explore_skill_max + cfg.alchemy_max + (max(t['Tier'] for t in cfg.tiers) if cfg.tiers else 0))
    row = [f'todos os pontos ({total_points})', total_points]
    for _, tl in runs:
        d = day_reaching(tl, total_points)
        row.append(f'dia {d}' if d else f'depois do dia {days}')
    print('\n**Pontos de habilidade:** as 9 skills somam ' + str(total_points) + ' pontos (1 por nível do jogador).\n' if md else f'\nPontos de habilidade: {total_points} no total.')
    print(table([row], ['skill e nível', 'nível do jogador'] + [name for name, _ in runs], md))

    if cfg.tiers and cfg.deposit_ores:
        first_req = next((r for r in cfg.skill_requirements if r['Skill'] == 'Deposits' and r['Level'] == 1), None)
        level = first_req['MinPlayerLevel'] if first_req else 1
        tier1 = tier_of(cfg, 1)
        units, raw, q, tot = ammo_cost(cfg, tier1['Defense'], 1.0, raw_value)['facetadas']
        print(f'\n**Custo do primeiro depósito** (faixa {tier1["Name"]}, defesa {tier1["Defense"]}, só facetadas de Rubi, elemento neutro): {units} facetadas = {fmt(q)} quartzos + {fmt(raw)} gemas brutas.\n' if md
              else f'\nPrimeiro deposito: {units} facetadas = {fmt(q)} q + {fmt(raw)} brutas')
        rows = []
        for name, tl in runs:
            d = day_reaching(tl, level)
            if not d:
                rows.append([name, f'depois do dia {days}', '-', '-'])
                continue
            window = tl[max(0, d - 7):d]
            income = sum(x['income_q'] for x in window) / len(window)
            rows.append([name, f'dia {d}', fmt(income), f'{q / income:.1f}' if income else '-'])
        print(table(rows, ['perfil', f'libera os depósitos (nível {level}) no', 'renda de quartzo/dia (média 7d)', 'dias de renda para o 1º depósito'], md))
        print('\nLeitura: o custo do primeiro depósito deve caber em poucos dias da renda do perfil quando ele libera os depósitos, sem competir com minas e vagonetes (que já estão de pé pelo nível exigido).')


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--days', type=int, default=90)
    ap.add_argument('--markdown', action='store_true')
    ap.add_argument('--raw-gem-value', type=float, default=2.5, help='valor hipotético de 1 gema bruta em quartzos (padrão 2,5)')
    ap.add_argument('--amethyst-value', type=float, default=12, help='valor hipotético de 1 ametista (= 1 ponto de energia de exploração), em quartzos')
    ap.add_argument('--explore-max', type=int, default=None, help='teto da barra de exploração (padrão: o da configuração)')
    ap.add_argument('--explore-minutes-per-point', type=float, default=20)
    ap.add_argument('--explore-max-options', default='30,72,108,144', help='tetos da barra de exploração a comparar na seção 3.6')
    ap.add_argument('--config', default=CONFIG)
    ap.add_argument('--only-veins', action='store_true', help='só as seções 6 e 7 (veios)')
    a = ap.parse_args()
    sys.stdout.reconfigure(encoding='utf-8')

    global cfg
    raw_config = load_config(a.config)
    cfg = Cfg(raw_config)
    if a.explore_max is None:
        a.explore_max = raw_config.get('Explore', {}).get('MaxEnergy', 30)
    if a.markdown:
        print(f'# Simulação da economia do Shards\n\nGerado por `Shards/tools/simulate_economy.py` a partir do `appsettings.json` ({a.days} dias).')
    if a.only_veins:
        report_veins(cfg, a.markdown)
        report_vein_fee(cfg, a.markdown)
        return
    report_static(cfg, a.markdown)
    results = report_timeline(cfg, a.days, a.markdown)
    report_capacity(cfg, results, a.markdown)
    report_deposits(cfg, a.markdown, a.raw_gem_value, a.explore_max, a.explore_minutes_per_point / 60, a.amethyst_value)
    report_visit_profiles(cfg, a.markdown, [int(x) for x in a.explore_max_options.split(',')], a.explore_minutes_per_point, a.raw_gem_value, a.amethyst_value)
    report_unlocks(cfg, a.days, a.markdown, a.raw_gem_value)
    report_potions(cfg, a.days, a.markdown)
    report_collection(cfg, a.days, a.markdown)
    report_veins(cfg, a.markdown)
    report_vein_fee(cfg, a.markdown)


if __name__ == '__main__':
    sys.exit(main())
