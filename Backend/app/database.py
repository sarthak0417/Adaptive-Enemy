"""
Relational storage (SRS 3.3) through the SQLAlchemy ORM.

SQLite file by default; set the DATABASE_URL environment variable to use PostgreSQL, e.g.
    DATABASE_URL=postgresql+psycopg2://user:pass@localhost/nexus_arena
All queries go through the ORM (parameterised statements, SRS S-02).
"""
import os
from datetime import datetime, timezone

from sqlalchemy import (Column, DateTime, Float, ForeignKey, Integer, String,
                        create_engine, Index)
from sqlalchemy.orm import declarative_base, sessionmaker

BASE_DIR = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DEFAULT_DB = "sqlite:///" + os.path.join(BASE_DIR, "nexus_arena.db").replace("\\", "/")
DATABASE_URL = os.environ.get("DATABASE_URL", DEFAULT_DB)

_engine_args = {"check_same_thread": False} if DATABASE_URL.startswith("sqlite") else {}
engine = create_engine(DATABASE_URL, connect_args=_engine_args, future=True)
SessionLocal = sessionmaker(bind=engine, autoflush=False, expire_on_commit=False, future=True)
Base = declarative_base()


def utcnow():
    return datetime.now(timezone.utc)


class Player(Base):
    __tablename__ = "players"
    player_id = Column(Integer, primary_key=True, autoincrement=True)
    username = Column(String(64), unique=True, nullable=False, index=True)
    created_at = Column(DateTime(timezone=True), default=utcnow, nullable=False)


class PlayerAction(Base):
    __tablename__ = "player_actions"
    id = Column(Integer, primary_key=True, autoincrement=True)
    player_id = Column(Integer, ForeignKey("players.player_id"), nullable=False, index=True)
    # "<uuid>:r<N>" - the run discriminator keeps separate attempts apart (no training leakage).
    session_id = Column(String(128), nullable=False, index=True)
    seq_num = Column(Integer, nullable=False)          # increases monotonically within a run
    action = Column(String(32), nullable=False)        # validated against the 8-action vocabulary
    distance = Column(Float, nullable=False, default=0.0)
    created_at = Column(DateTime(timezone=True), default=utcnow, nullable=False)


Index("ix_actions_session_seq", PlayerAction.session_id, PlayerAction.seq_num)


def init_db():
    Base.metadata.create_all(engine)
