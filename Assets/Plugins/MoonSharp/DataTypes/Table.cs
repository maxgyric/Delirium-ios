using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter.DataStructs;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// A class representing a Lua table.
	/// </summary>
	public class Table : RefIdObject, IScriptPrivateResource
	{
		// Changed for Garry's Mod's addons (README.txt): the pairs were a linked list with three dictionaries over it (a
		// node, a pair and two boxes a field: slow, and a kilobyte for a small table). Now: 1..n in an array, the rest in
		// one open hash in the order it came (what pairs() goes by); a field set to nil keeps its place till the next
		// growth, so a loop may clear what it's going over.
		struct Slot { public int Hash, Next; public DynValue Key, Value; }
		static readonly DynValue[] s_NoValues = new DynValue[0];
		DynValue[] m_Arr = s_NoValues; // keys 1..m_ArrN
		int m_ArrN;
		Slot[] m_Slots;
		int[] m_Buckets;               // (a slot's number + 1)
		int m_SlotN, m_IntSlots;
		readonly Script m_Owner;

		int m_InitArray = 0;
		int m_CachedLength = -1;

		/// <summary>
		/// Initializes a new instance of the <see cref="Table"/> class.
		/// </summary>
		/// <param name="owner">The owner script.</param>
		public Table(Script owner)
		{
			m_Owner = owner;
		}

		static bool Dead(DynValue v) { return v == null || v.IsNil(); }
		static int HashOf(string s) { return ((int)DataType.String << 27) ^ s.GetHashCode(); } // (as DynValue.GetHashCode's: a constant's is worked out once)

		int FindString(string s, int hash)
		{
			if (m_Buckets == null) return -1;
			var slots = m_Slots;
			for (int i = m_Buckets[hash & (m_Buckets.Length - 1)] - 1; i >= 0; i = slots[i].Next)
				if (slots[i].Hash == hash)
				{
					var k = slots[i].Key;
					if (k.Type == DataType.String) { string t = k.String; if ((object)t == (object)s || t == s) return i; }
				}
			return -1;
		}
		int FindKey(DynValue key)
		{
			if (m_Buckets == null) return -1;
			int hash = key.GetHashCode();
			if (key.Type == DataType.String) return FindString(key.String, hash);
			var slots = m_Slots;
			for (int i = m_Buckets[hash & (m_Buckets.Length - 1)] - 1; i >= 0; i = slots[i].Next)
				if (slots[i].Hash == hash && slots[i].Key.Equals(key)) return i;
			return -1;
		}

		void Regrow()
		{
			// the dead left out; twice the room when it's still over half full
			int live = 0;
			for (int i = 0; i < m_SlotN; i++) if (!Dead(m_Slots[i].Value)) live++;
			int size = 4;
			while (size < live * 2 || size <= live) size *= 2;
			var slots = new Slot[size];
			var buckets = new int[size];
			int n = 0;
			m_IntSlots = 0;
			for (int i = 0; i < m_SlotN; i++)
			{
				if (Dead(m_Slots[i].Value)) continue;
				var q = m_Slots[i];
				int b = q.Hash & (size - 1);
				q.Next = buckets[b] - 1;
				slots[n] = q;
				buckets[b] = ++n;
				if (q.Key.Type == DataType.Number) m_IntSlots++;
			}
			m_Slots = slots;
			m_Buckets = buckets;
			m_SlotN = n;
		}

		void AddSlot(DynValue key, DynValue value)
		{
			if (m_Buckets == null || m_SlotN >= m_Slots.Length) Regrow();
			int hash = key.GetHashCode(), b = hash & (m_Buckets.Length - 1);
			m_Slots[m_SlotN] = new Slot { Hash = hash, Next = m_Buckets[b] - 1, Key = key, Value = value };
			m_Buckets[b] = ++m_SlotN;
			if (key.Type == DataType.Number) m_IntSlots++;
		}

		void SetHash(int at, DynValue key, DynValue value)
		{
			if (at >= 0) { m_Slots[at].Value = value; return; }
			if (value.IsNil()) return;
			AddSlot(key.ReadOnly ? key : key.Clone(true), value);
		}

		void SetInt(int key, DynValue value)
		{
			if (key >= 1 && key <= m_ArrN)
			{
				m_Arr[key - 1] = value;
				if (value.IsNil())
				{
					if (key == m_ArrN) while (m_ArrN > 0 && Dead(m_Arr[m_ArrN - 1])) m_Arr[--m_ArrN] = null;
					if (m_CachedLength >= key) m_CachedLength = key - 1; else if (m_CachedLength < 0) m_CachedLength = -1;
				}
				else if (m_CachedLength == key - 1) m_CachedLength = -1;
				return;
			}
			if (key == m_ArrN + 1 && !value.IsNil())
			{
				if (m_IntSlots > 0) { int was = FindKey(DynValue.NewNumber(key)); if (was >= 0) m_Slots[was].Value = DynValue.Nil; }
				if (m_ArrN == m_Arr.Length) System.Array.Resize(ref m_Arr, m_ArrN < 4 ? 4 : m_ArrN * 2);
				m_Arr[m_ArrN++] = value;
				if (m_CachedLength == key - 1) m_CachedLength = m_IntSlots > 0 ? -1 : key;
				// (what was waiting past the end joins)
				while (m_IntSlots > 0)
				{
					int at = FindKey(DynValue.NewNumber(m_ArrN + 1));
					if (at < 0 || Dead(m_Slots[at].Value)) break;
					if (m_ArrN == m_Arr.Length) System.Array.Resize(ref m_Arr, m_ArrN * 2);
					m_Arr[m_ArrN++] = m_Slots[at].Value;
					m_Slots[at].Value = DynValue.Nil;
				}
				return;
			}
			var k = DynValue.NewNumber(key).AsReadOnly();
			SetHash(m_IntSlots > 0 ? FindKey(k) : -1, k, value);
			m_CachedLength = -1;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Table"/> class.
		/// </summary>
		/// <param name="owner">The owner.</param>
		/// <param name="arrayValues">The values for the "array-like" part of the table.</param>
		public Table(Script owner, params DynValue[] arrayValues)
			: this(owner)
		{
			for (int i = 0; i < arrayValues.Length; i++)
			{
				this.Set(DynValue.NewNumber(i + 1), arrayValues[i]);
			}
		}

		/// <summary>
		/// Gets the script owning this resource.
		/// </summary>
		public Script OwnerScript
		{
			get { return m_Owner; }
		}

		/// <summary>
		/// Removes all items from the Table.
		/// </summary>
		public void Clear()
		{
			m_Arr = s_NoValues;
			m_ArrN = 0;
			m_Slots = null;
			m_Buckets = null;
			m_SlotN = m_IntSlots = 0;
			m_CachedLength = -1;
		}

		/// <summary>
		/// Gets the integral key from a double.
		/// </summary>
		private int GetIntegralKey(double d)
		{
			int v = ((int)d);

			if (d >= 1.0 && d == v)
				return v;

			return -1;
		}

		/// <summary>
		/// Gets or sets the 
		/// <see cref="System.Object" /> with the specified key(s).
		/// This will marshall CLR and MoonSharp objects in the best possible way.
		/// Multiple keys can be used to access subtables.
		/// </summary>
		/// <value>
		/// The <see cref="System.Object" />.
		/// </value>
		/// <param name="keys">The keys to access the table and subtables</param>
		public object this[params object[] keys]
		{
			get
			{
				return Get(keys).ToObject();
			}
			set
			{
				Set(keys, DynValue.FromObject(OwnerScript, value));
			}
		}

		/// <summary>
		/// Gets or sets the <see cref="System.Object"/> with the specified key(s).
		/// This will marshall CLR and MoonSharp objects in the best possible way.
		/// </summary>
		/// <value>
		/// The <see cref="System.Object"/>.
		/// </value>
		/// <param name="key">The key.</param>
		/// <returns></returns>
		public object this[object key]
		{
			get
			{
				return Get(key).ToObject();
			}
			set
			{
				Set(key, DynValue.FromObject(OwnerScript, value));
			}
		}

		private Table ResolveMultipleKeys(object[] keys, out object key)
		{
			//Contract.Ensures(Contract.Result<Table>() != null);
			//Contract.Requires(keys != null);

			Table t = this;
			key = (keys.Length > 0) ? keys[0] : null;

			for (int i = 1; i < keys.Length; ++i)
			{
				DynValue vt = t.RawGet(key);

				if (vt == null)
					throw new ScriptRuntimeException("Key '{0}' did not point to anything");

				if (vt.Type != DataType.Table)
					throw new ScriptRuntimeException("Key '{0}' did not point to a table");

				t = vt.Table;
				key = keys[i];
			}

			return t;
		}

		/// <summary>
		/// Append the value to the table using the next available integer index.
		/// </summary>
		/// <param name="value">The value.</param>
		public void Append(DynValue value)
		{
			this.CheckScriptOwnership(value);
			SetInt(Length + 1, value);
		}

		#region Set

		/// <summary>
		/// Sets the value associated to the specified key.
		/// </summary>
		/// <param name="key">The key.</param>
		/// <param name="value">The value.</param>
		public void Set(string key, DynValue value)
		{
			if (key == null)
				throw ScriptRuntimeException.TableIndexIsNil();

			this.CheckScriptOwnership(value);
			int at = FindString(key, HashOf(key));
			if (at >= 0) m_Slots[at].Value = value;
			else if (!value.IsNil()) AddSlot(DynValue.NewString(key).AsReadOnly(), value);
		}

		/// <summary>
		/// Sets the value associated to the specified key.
		/// </summary>
		/// <param name="key">The key.</param>
		/// <param name="value">The value.</param>
		public void Set(int key, DynValue value)
		{
			this.CheckScriptOwnership(value);
			SetInt(key, value);
		}

		/// <summary>
		/// Sets the value associated to the specified key.
		/// </summary>
		/// <param name="key">The key.</param>
		/// <param name="value">The value.</param>
		public void Set(DynValue key, DynValue value)
		{
			if (key.IsNilOrNan())
			{
				if (key.IsNil())
					throw ScriptRuntimeException.TableIndexIsNil();
				else
					throw ScriptRuntimeException.TableIndexIsNaN();
			}

			if (key.Type == DataType.String)
			{
				this.CheckScriptOwnership(value);
				SetHash(FindString(key.String, key.GetHashCode()), key, value);
				return;
			}

			if (key.Type == DataType.Number)
			{
				int idx = GetIntegralKey(key.Number);

				if (idx > 0)
				{
					Set(idx, value);
					return;
				}
			}

			this.CheckScriptOwnership(key);
			this.CheckScriptOwnership(value);

			SetHash(FindKey(key), key, value);
		}

		/// <summary>
		/// Sets the value associated with the specified key.
		/// </summary>
		/// <param name="key">The key.</param>
		/// <param name="value">The value.</param>
		public void Set(object key, DynValue value)
		{
			if (key == null)
				throw ScriptRuntimeException.TableIndexIsNil();

			if (key is string)
				Set((string)key, value);
			else if (key is int)
				Set((int)key, value);
			else
				Set(DynValue.FromObject(OwnerScript, key), value);
		}

		/// <summary>
		/// Sets the value associated with the specified keys.
		/// Multiple keys can be used to access subtables.
		/// </summary>
		/// <param name="key">The keys.</param>
		/// <param name="value">The value.</param>
		public void Set(object[] keys, DynValue value)
		{
			if (keys == null || keys.Length <= 0)
				throw ScriptRuntimeException.TableIndexIsNil();

			object key;
			ResolveMultipleKeys(keys, out key).Set(key, value);
		}

		#endregion

		#region Get

		/// <summary>
		/// Gets the value associated with the specified key.
		/// </summary>
		/// <param name="key">The key.</param>
		public DynValue Get(string key)
		{
			//Contract.Ensures(Contract.Result<DynValue>() != null);
			return RawGet(key) ?? DynValue.Nil;
		}

		/// <summary>
		/// Gets the value associated with the specified key.
		/// </summary>
		/// <param name="key">The key.</param>
		public DynValue Get(int key)
		{
			//Contract.Ensures(Contract.Result<DynValue>() != null);
			return RawGet(key) ?? DynValue.Nil;
		}

		/// <summary>
		/// Gets the value associated with the specified key.
		/// </summary>
		/// <param name="key">The key.</param>
		public DynValue Get(DynValue key)
		{
			//Contract.Ensures(Contract.Result<DynValue>() != null);
			return RawGet(key) ?? DynValue.Nil;
		}

		/// <summary>
		/// Gets the value associated with the specified key.
		/// (expressed as a <see cref="System.Object"/>).
		/// </summary>
		/// <param name="key">The key.</param>
		public DynValue Get(object key)
		{
			//Contract.Ensures(Contract.Result<DynValue>() != null);
			return RawGet(key) ?? DynValue.Nil;
		}

		/// <summary>
		/// Gets the value associated with the specified keys (expressed as an 
		/// array of <see cref="System.Object"/>).
		/// This will marshall CLR and MoonSharp objects in the best possible way.
		/// Multiple keys can be used to access subtables.
		/// </summary>
		/// <param name="keys">The keys to access the table and subtables</param>
		public DynValue Get(params object[] keys)
		{
			//Contract.Ensures(Contract.Result<DynValue>() != null);
			return RawGet(keys) ?? DynValue.Nil;
		}

		#endregion

		#region RawGet

		/// <summary>
		/// Gets the value associated with the specified key,
		/// without bringing to Nil the non-existant values.
		/// </summary>
		/// <param name="key">The key.</param>
		public DynValue RawGet(string key)
		{
			int at = m_Buckets == null ? -1 : FindString(key, HashOf(key));
			return at >= 0 ? m_Slots[at].Value : null;
		}

		/// <summary>
		/// Gets the value associated with the specified key,
		/// without bringing to Nil the non-existant values.
		/// </summary>
		/// <param name="key">The key.</param>
		public DynValue RawGet(int key)
		{
			if (key >= 1 && key <= m_ArrN) return m_Arr[key - 1];
			if (m_IntSlots == 0) return null;
			int at = FindKey(DynValue.NewNumber(key));
			return at >= 0 ? m_Slots[at].Value : null;
		}

		/// <summary>
		/// Gets the value associated with the specified key,
		/// without bringing to Nil the non-existant values.
		/// </summary>
		/// <param name="key">The key.</param>
		public DynValue RawGet(DynValue key)
		{
			if (key.Type == DataType.Number)
			{
				int idx = GetIntegralKey(key.Number);
				if (idx > 0)
				{
					if (idx <= m_ArrN) return m_Arr[idx - 1];
					if (m_IntSlots == 0) return null;
				}
			}
			if (m_Buckets == null) return null;
			int at = key.Type == DataType.String ? FindString(key.String, key.GetHashCode()) : FindKey(key);
			return at >= 0 ? m_Slots[at].Value : null;
		}

		/// <summary>
		/// Gets the value associated with the specified key,
		/// without bringing to Nil the non-existant values.
		/// </summary>
		/// <param name="key">The key.</param>
		public DynValue RawGet(object key)
		{
			if (key == null)
				return null;

			if (key is string)
				return RawGet((string)key);

			if (key is int)
				return RawGet((int)key);

			return RawGet(DynValue.FromObject(OwnerScript, key));
		}

		/// <summary>
		/// Gets the value associated with the specified keys (expressed as an
		/// array of <see cref="System.Object"/>).
		/// This will marshall CLR and MoonSharp objects in the best possible way.
		/// Multiple keys can be used to access subtables.
		/// </summary>
		/// <param name="keys">The keys to access the table and subtables</param>
		public DynValue RawGet(params object[] keys)
		{
			if (keys == null || keys.Length <= 0)
				return null;

			object key;
			return ResolveMultipleKeys(keys, out key).RawGet(key);
		}

		#endregion

		#region Remove

		/// <summary>
		/// Remove the value associated with the specified key from the table.
		/// </summary>
		/// <param name="key">The key.</param>
		/// <returns><c>true</c> if values was successfully removed; otherwise, <c>false</c>.</returns>
		public bool Remove(string key)
		{
			return Remove(DynValue.NewString(key));
		}

		/// <summary>
		/// Remove the value associated with the specified key from the table.
		/// </summary>
		/// <param name="key">The key.</param>
		/// <returns><c>true</c> if values was successfully removed; otherwise, <c>false</c>.</returns>
		public bool Remove(int key)
		{
			bool had = !Dead(RawGet(key));
			if (had) SetInt(key, DynValue.Nil);
			return had;
		}

		/// <summary>
		/// Remove the value associated with the specified key from the table.
		/// </summary>
		/// <param name="key">The key.</param>
		/// <returns><c>true</c> if values was successfully removed; otherwise, <c>false</c>.</returns>
		public bool Remove(DynValue key)
		{
			if (key.Type == DataType.Number)
			{
				int idx = GetIntegralKey(key.Number);
				if (idx > 0)
					return Remove(idx);
			}

			int at = FindKey(key);
			if (at < 0 || Dead(m_Slots[at].Value)) return false;
			m_Slots[at].Value = DynValue.Nil;
			return true;
		}

		/// <summary>
		/// Remove the value associated with the specified key from the table.
		/// </summary>
		/// <param name="key">The key.</param>
		/// <returns><c>true</c> if values was successfully removed; otherwise, <c>false</c>.</returns>
		public bool Remove(object key)
		{
			if (key is string)
				return Remove((string)key);

			if (key is int)
				return Remove((int)key);

			return Remove(DynValue.FromObject(OwnerScript, key));
		}

		/// <summary>
		/// Remove the value associated with the specified keys from the table.
		/// Multiple keys can be used to access subtables.
		/// </summary>
		/// <param name="key">The key.</param>
		/// <returns><c>true</c> if values was successfully removed; otherwise, <c>false</c>.</returns>
		public bool Remove(params object[] keys)
		{
			if (keys == null || keys.Length <= 0)
				return false;

			object key;
			return ResolveMultipleKeys(keys, out key).Remove(key);
		}

		#endregion

		/// <summary>
		/// Collects the dead keys. This frees up memory but invalidates pending iterators.
		/// It's called automatically internally when the semantics of Lua tables allow, but can be forced
		/// externally if it's known that no iterators are pending.
		/// </summary>
		public void CollectDeadKeys()
		{
			if (m_Buckets != null) Regrow();
			m_CachedLength = -1;
		}


		/// <summary>
		/// Returns the next pair from a value
		/// </summary>
		public TablePair? NextKey(DynValue v)
		{
			int slot = 0;
			if (!v.IsNil())
			{
				int idx = v.Type == DataType.Number ? GetIntegralKey(v.Number) : -1;
				int at = idx > 0 && idx <= m_ArrN ? -1 : FindKey(v);
				if (at >= 0) { slot = at + 1; idx = m_ArrN; }
				else if (idx <= 0) return TablePair.Nil; // (a key that's gone: it was cleared and swept as the loop went; the loop ends)
				for (int i = idx; i < m_ArrN; i++)
					if (!Dead(m_Arr[i])) return new TablePair(DynValue.NewNumber(i + 1), m_Arr[i]);
			}
			else
				for (int i = 0; i < m_ArrN; i++)
					if (!Dead(m_Arr[i])) return new TablePair(DynValue.NewNumber(i + 1), m_Arr[i]);
			for (; slot < m_SlotN; slot++)
				if (!Dead(m_Slots[slot].Value)) return new TablePair(m_Slots[slot].Key, m_Slots[slot].Value);
			return TablePair.Nil;
		}


		/// <summary>
		/// Gets the length of the "array part".
		/// </summary>
		public int Length
		{
			get
			{
				if (m_CachedLength < 0)
				{
					int n = 0;
					while (n < m_ArrN && !Dead(m_Arr[n])) n++;
					if (n == m_ArrN && m_IntSlots > 0) while (!Dead(RawGet(n + 1))) n++;
					m_CachedLength = n;
				}

				return m_CachedLength;
			}
		}

		internal void InitNextArrayKeys(DynValue val, bool lastpos)
		{
			if (val.Type == DataType.Tuple && lastpos)
			{
				foreach (DynValue v in val.Tuple)
					InitNextArrayKeys(v, true);
			}
			else
			{
				Set(++m_InitArray, val.ToScalar());
			}
		}

		/// <summary>
		/// Gets the meta-table associated with this instance.
		/// </summary>
		public Table MetaTable
		{
			get { return m_MetaTable; }
			set { this.CheckScriptOwnership(m_MetaTable); m_MetaTable = value; }
		}
		private Table m_MetaTable;



		/// <summary>
		/// Enumerates the key/value pairs.
		/// </summary>
		/// <returns></returns>
		public IEnumerable<TablePair> Pairs
		{
			get
			{
				return All();
			}
		}

		/// <summary>
		/// Enumerates the keys.
		/// </summary>
		/// <returns></returns>
		public IEnumerable<DynValue> Keys
		{
			get
			{
				return All().Select(n => n.Key);
			}
		}

		/// <summary>
		/// Enumerates the values
		/// </summary>
		/// <returns></returns>
		public IEnumerable<DynValue> Values
		{
			get
			{
				return All().Select(n => n.Value);
			}
		}

		IEnumerable<TablePair> All()
		{
			for (int i = 0; i < m_ArrN; i++) if (!Dead(m_Arr[i])) yield return new TablePair(DynValue.NewNumber(i + 1), m_Arr[i]);
			for (int i = 0; i < m_SlotN; i++) if (!Dead(m_Slots[i].Value)) yield return new TablePair(m_Slots[i].Key, m_Slots[i].Value);
		}
	}
}
