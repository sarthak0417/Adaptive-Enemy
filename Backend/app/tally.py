"""
Tier 1 - In-Run Tally Predictor (SRS 2.1, 2.9).

A Markov n-gram frequency counter with hierarchical back-off:
    bigram context (A_{t-2}, A_{t-1})  -> trusted only if seen >= min_count times
    unigram context (A_{t-1})          -> trusted only if seen >= min_count times
    otherwise                          -> not trusted (caller falls back)

min_count = 3 is the "3-Repetition Habit Rule": a pattern must have happened at least
three times in this run before the boss treats it as a habit. Memory lives only for the
current run and is flushed on /new-run (player defeat / restart).
"""
from collections import Counter, defaultdict


class TallyPredictor:
    """
    min_count : the habit (context -> same next action) must have happened at least this
                many times (SRS 2.9: a combo executed three times reaches the threshold).
    min_share : that continuation must also be at least this share of everything that
                followed the context. Without it, purely random play also "reaches 3"
                after a while (measured: 73 % false-trust on random input vs ~0 % with it).
    """

    def __init__(self, min_count: int = 3, min_share: float = 0.5):
        self.min_count = min_count
        self.min_share = min_share
        self.bigram = defaultdict(Counter)    # (a2, a1) -> Counter(next)
        self.unigram = defaultdict(Counter)   # a1 -> Counter(next)
        self.counts = Counter()               # how often each action occurred this run
        self.history = []                     # actions in this run, in order

    # ------------------------------------------------------------ learning
    def observe(self, action: str):
        h = self.history
        if len(h) >= 1:
            self.unigram[h[-1]][action] += 1
        if len(h) >= 2:
            self.bigram[(h[-2], h[-1])][action] += 1
        h.append(action)
        self.counts[action] += 1

    def reset(self):
        self.bigram.clear()
        self.unigram.clear()
        self.counts.clear()
        self.history.clear()

    # ---------------------------------------------------------- prediction
    def predict(self):
        """
        Returns (action, context, support, confidence) or None when no context is trusted.
            context    : "bigram" | "unigram"
            support    : how many times this exact habit (context -> action) happened (>= min_count)
            confidence : share of that context's continuations that were `action`
        """
        h = self.history
        if len(h) >= 2:
            c = self.bigram.get((h[-2], h[-1]))
            r = self._pick(c, "bigram")
            if r:
                return r
        if len(h) >= 1:
            c = self.unigram.get(h[-1])
            r = self._pick(c, "unigram")
            if r:
                return r
        return None

    def _pick(self, counter, context):
        if not counter:
            return None
        support = sum(counter.values())
        action, n = counter.most_common(1)[0]
        if n < self.min_count or n / support < self.min_share:
            return None
        return action, context, n, n / support

    def mode(self):
        """Most frequent action this run (None if empty)."""
        return self.counts.most_common(1)[0][0] if self.counts else None
