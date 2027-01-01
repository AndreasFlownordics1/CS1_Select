using System;
using System.Collections.Generic;

namespace CS1Select
{
    /// <summary>A change where things come into the city or leave it.</summary>
    public abstract class CityStep : IStep
    {
        protected InstanceID[] Ids;
        /// <summary>What has left the city, while it is away.</summary>
        private Blueprint _away;
        private Objects.Gone _objects;
        /// <summary>The nodes that become one at the end of it, when that is known, and what is needed to make them two again.</summary>
        private List<Pair> _pairs;
        private Blueprint _joined;
        private readonly int _count;

        public bool Done { get; protected set; }
        public abstract string What { get; }
        /// <summary>How many it could not do the last time, and what the first of them ran into.</summary>
        public int Failed { get; private set; }
        public string Error { get; private set; }
        /// <summary>Called when it is over, with what the player wants to see then.</summary>
        public Action<CityStep, InstanceID[]> Finished;

        protected CityStep(InstanceID[] ids, int count) { Ids = ids; _count = count; }

        protected void Use(List<Pair> pairs) { _pairs = pairs; }

        protected string Named(string how) { return string.Format(how, Text.Count(_count, Text.OneThing, Text.ManyThings)); }

        public abstract void Do();
        public abstract void Undo();

        public virtual void Swap(Dictionary<uint, uint> now)
        {
            uint to;
            Ids = Array.ConvertAll(Ids, delegate(InstanceID id) { return now.TryGetValue(id.RawData, out to) ? new InstanceID { RawData = to } : id; });
            if (_away != null) _away.Swap(now);
            if (_joined != null) _joined.Swap(now);
            if (_pairs != null) _pairs = _pairs.ConvertAll(delegate(Pair p)
            {
                if (now.TryGetValue(p.Gone.RawData, out to)) p.Gone = new InstanceID { RawData = to };
                if (now.TryGetValue(p.Stays.RawData, out to)) p.Stays = new InstanceID { RawData = to };
                return p;
            });
        }

        private void Blame(int failed, string error) { Failed = failed; Error = error; }
        private void Also(Blueprint b) { Blame(Failed + b.Failed, Error ?? b.Error); }

        /// <summary>Runs a part of it. Whatever happens, the next part has to come.</summary>
        protected void Safely(Action what) { try { what(); } catch (Exception e) { Blame(Failed + 1, Error ?? e.ToString()); } }

        protected void Begin()
        {
            Blame(0, null);
            // What was moved a moment ago has to be finished first.
            MoveStep.Tick(true);
        }

        protected void Take(InstanceID[] show)
        {
            Begin();
            Part();
            Blueprint b = null;
            Work.Simulation(delegate { Safely(delegate { b = Blueprint.ToDelete(Ids); }); });
            Work.Drawing(delegate { Safely(delegate { if (b != null) b.Ask(); }); });
            Work.Simulation(delegate { Safely(delegate { if (b == null) return; _away = b; b.Remove(); Also(b); }); });
            Work.Drawing(delegate { Safely(delegate { MoveStep.Catch(); Objects.Gone gone = Objects.Gone.Take(Ids); if (gone != null) _objects = gone; }); });
            End(delegate { return show; });
        }

        protected void Bring()
        {
            Begin();
            Work.Simulation(delegate { Safely(delegate
            {
                Blueprint b = _away;
                if (b == null) return;
                b.Make(new Placing { Same = true });
                Also(b);
                _away = null;
            }); });
            Work.Drawing(delegate { Safely(delegate { if (_objects == null) return; _objects.Bring(); _objects = null; }); });
            Join(null);
            End(delegate { return Ids; });
        }

        /// <param name="joins">Whether nodes that come close to others become one with them.</param>
        protected void Make(Blueprint of, Placing where, bool joins)
        {
            Begin();
            Work.Simulation(delegate { Safely(delegate { Ids = of.Make(where); Also(of); }); });
            Work.Drawing(delegate { Safely(delegate
            {
                int failed;
                List<InstanceID> all = new List<InstanceID>(Ids);
                all.AddRange(of.MakeObjects(where, out failed));
                Ids = all.ToArray();
                Blame(Failed + failed, Error);
            }); });
            if (joins) Join(delegate { return Joints.Find(of.MadeNodes()); });
            End(delegate { return Ids; });
        }

        /// <summary>Makes nodes one, the same ones as the last time if there was one.</summary>
        /// <param name="find">Finds them the first time.</param>
        protected void Join(Func<List<Pair>> find)
        {
            if (find == null && _pairs == null) return;
            Blueprint b = null;
            Work.Simulation(delegate { Safely(delegate
            {
                if (_pairs == null) _pairs = find();
                if (_pairs.Count > 0) b = Blueprint.ToJoin(_pairs);
            }); });
            Work.Drawing(delegate { Safely(delegate { if (b != null) b.Ask(); }); });
            Work.Simulation(delegate { Safely(delegate { if (b == null) return; _joined = b; b.Join(); Also(b); }); });
        }

        /// <summary>And two again. Before anything else is taken back.</summary>
        protected void Part()
        {
            Work.Simulation(delegate { Safely(delegate
            {
                Blueprint b = _joined;
                if (b == null) return;
                _joined = null;
                b.Make(new Placing { Same = true });
                Also(b);
            }); });
        }

        protected void End(Func<InstanceID[]> show) { Work.Drawing(delegate { if (Finished != null) Finished(this, show()); }); }
    }

    /// <summary>Takes things out of the city.</summary>
    public class DeleteStep : CityStep
    {
        public DeleteStep(InstanceID[] ids) : base(ids, ids.Length) { Done = true; }

        public override string What { get { return Named(Text.DidDelete); } }
        public override void Do() { Done = true; Take(new InstanceID[0]); }
        public override void Undo() { Done = false; Bring(); }
    }

    /// <summary>Puts a copy of something into the city.</summary>
    public class CopyStep : CityStep
    {
        private Blueprint _of;
        private readonly Placing _where;
        private readonly bool _joins, _loaded;
        private InstanceID[] _before;

        /// <param name="before">What was selected, for when it is taken back.</param>
        /// <param name="joins">Whether its nodes become one with others that are close.</param>
        public CopyStep(Blueprint of, Placing where, bool joins, InstanceID[] before) : base(new InstanceID[0], of.Count) { _of = of; _where = where; _joins = joins; _loaded = of.Loaded; _before = before; Done = true; }

        public override string What { get { return Named(_loaded ? Text.DidLoad : _where.Mirror.HasValue ? Text.DidMirror : Text.DidCopy); } }

        public override void Do()
        {
            Done = true;
            if (_of == null) { Bring(); return; }
            // The next time, the same copies come back, with what has been done to them.
            Make(_of, _where, _joins);
            _of = null;
        }

        public override void Undo() { Done = false; Take(_before); }

        public override void Swap(Dictionary<uint, uint> now)
        {
            base.Swap(now);
            uint to;
            _before = Array.ConvertAll(_before, delegate(InstanceID id) { return now.TryGetValue(id.RawData, out to) ? new InstanceID { RawData = to } : id; });
        }
    }

    /// <summary>A move that ended with nodes on top of others. They are taken back together.</summary>
    public class JoinStep : CityStep
    {
        private readonly MoveStep _move;
        private readonly int _nodes;
        private bool _again;

        /// <param name="move">It has been made already.</param>
        public JoinStep(MoveStep move, List<Pair> pairs) : base(move.Ids, move.Ids.Length) { _move = move; _nodes = pairs.Count; Use(pairs); Done = true; }

        public override string What { get { return string.Format(Text.DidJoin, _move.What, Text.Count(_nodes, Text.OneNode, Text.ManyNodes)); } }

        public override void Do()
        {
            Done = true;
            Begin();
            if (_again) { _move.Do(); Work.Drawing(delegate { MoveStep.Tick(true); }); }
            _again = true;
            Join(null);
            End(delegate { return Ids; });
        }

        public override void Undo()
        {
            Done = false;
            Begin();
            Part();
            Work.Drawing(delegate { _move.Undo(); });
            // The simulation has done it when this comes.
            Work.Simulation(delegate { });
            End(delegate { return Ids; });
        }

        public override void Swap(Dictionary<uint, uint> now) { base.Swap(now); _move.Swap(now); }
    }
}
