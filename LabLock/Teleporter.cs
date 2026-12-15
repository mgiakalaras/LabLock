using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace LabLock
{
    /// <summary>One blocking rule of the Pi-hole: an exact domain (type 1) or a regular expression (type 3).</summary>
    internal sealed class PiholeRule
    {
        public int Type;
        public string Domain;
        public string Comment;
    }

    /// <summary>
    /// Reads the blocking rules out of a Pi-hole Teleporter backup (.zip with etc/pihole/gravity.db) or out of
    /// gravity.db itself. It needs no extra DLL: the zip is read with DeflateStream and the SQLite file with a
    /// small reader of its table pages, which is all a read-only list of a few thousand rows needs.
    /// </summary>
    internal static class Teleporter
    {
        public static List<PiholeRule> Load(string path)
        {
            byte[] db = path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? FromZip(path, "gravity.db") : File.ReadAllBytes(path);
            if (db == null) throw new InvalidDataException("There is no gravity.db in this file. Choose the Teleporter backup of the Pi-hole.");
            SqliteFile file = new SqliteFile(db);
            List<PiholeRule> rules = new List<PiholeRule>();
            foreach (Dictionary<string, object> row in file.ReadTable("domainlist"))
            {
                int type = Convert.ToInt32(Value(row, "type") ?? -1);
                int enabled = Convert.ToInt32(Value(row, "enabled") ?? 1);
                if ((type != 1 && type != 3) || enabled == 0) continue;
                PiholeRule rule = new PiholeRule();
                rule.Type = type;
                rule.Domain = Convert.ToString(Value(row, "domain")) ?? "";
                rule.Comment = Convert.ToString(Value(row, "comment")) ?? "";
                if (rule.Domain.Length > 0) rules.Add(rule);
            }
            return rules;
        }

        private static object Value(Dictionary<string, object> row, string name)
        {
            object value;
            return row.TryGetValue(name, out value) ? value : null;
        }

        // ------------------------------------------------------------------ zip

        private static ushort U16(byte[] b, int at)
        {
            return (ushort)(b[at] | (b[at + 1] << 8));
        }

        private static int I32(byte[] b, int at)
        {
            return b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24);
        }

        /// <summary>The first file in the zip whose name ends with the given name, unpacked; null when there is none.</summary>
        public static byte[] FromZip(string zipPath, string endsWith)
        {
            byte[] zip = File.ReadAllBytes(zipPath);
            int end = -1;
            for (int i = zip.Length - 22; i >= Math.Max(0, zip.Length - 65557); i--)
            {
                if (I32(zip, i) == 0x06054b50) { end = i; break; }
            }
            if (end < 0) throw new InvalidDataException("This is not a zip file.");
            int count = U16(zip, end + 10);
            int at = I32(zip, end + 16);
            for (int n = 0; n < count && at + 46 <= zip.Length; n++)
            {
                if (I32(zip, at) != 0x02014b50) break;
                int method = U16(zip, at + 10);
                int packed = I32(zip, at + 20);
                int size = I32(zip, at + 24);
                int nameLength = U16(zip, at + 28);
                int extraLength = U16(zip, at + 30);
                int commentLength = U16(zip, at + 32);
                int local = I32(zip, at + 42);
                string name = Encoding.UTF8.GetString(zip, at + 46, nameLength);
                at += 46 + nameLength + extraLength + commentLength;
                if (!name.EndsWith(endsWith, StringComparison.OrdinalIgnoreCase)) continue;

                int data = local + 30 + U16(zip, local + 26) + U16(zip, local + 28);
                if (method == 0)
                {
                    byte[] stored = new byte[size];
                    Buffer.BlockCopy(zip, data, stored, 0, size);
                    return stored;
                }
                if (method != 8) throw new InvalidDataException("The zip uses a packing LabLock cannot read.");
                using (MemoryStream input = new MemoryStream(zip, data, packed))
                using (DeflateStream inflate = new DeflateStream(input, CompressionMode.Decompress))
                using (MemoryStream output = new MemoryStream(Math.Max(size, 1024)))
                {
                    inflate.CopyTo(output);
                    return output.ToArray();
                }
            }
            return null;
        }
    }

    /// <summary>A read-only reader of the tables of an SQLite 3 file held in memory (no indexes, no writing).</summary>
    internal sealed class SqliteFile
    {
        private readonly byte[] db;
        private readonly int pageSize;
        private readonly int usable;

        public SqliteFile(byte[] bytes)
        {
            db = bytes;
            if (db.Length < 100 || Encoding.ASCII.GetString(db, 0, 15) != "SQLite format 3") throw new InvalidDataException("gravity.db is not an SQLite file.");
            int size = (db[16] << 8) | db[17];
            pageSize = size == 1 ? 65536 : size;
            usable = pageSize - db[20];
        }

        private int Page(int number)
        {
            return (number - 1) * pageSize;
        }

        private static long Varint(byte[] b, ref int at)
        {
            long value = 0;
            for (int i = 0; i < 8; i++)
            {
                byte c = b[at++];
                value = (value << 7) + (c & 0x7f);
                if ((c & 0x80) == 0) return value;
            }
            return (value << 8) | b[at++];
        }

        private int Be32(int at)
        {
            return (db[at] << 24) | (db[at + 1] << 16) | (db[at + 2] << 8) | db[at + 3];
        }

        /// <summary>The rows of a table b-tree, each as the bytes of its record.</summary>
        private void Walk(int pageNumber, List<byte[]> records, int depth)
        {
            if (depth > 40 || pageNumber < 1 || Page(pageNumber) >= db.Length) return;
            int start = Page(pageNumber);
            int header = pageNumber == 1 ? start + 100 : start;
            byte kind = db[header];
            int cells = (db[header + 3] << 8) | db[header + 4];
            int pointers = header + (kind == 0x05 ? 12 : 8);

            for (int i = 0; i < cells; i++)
            {
                int cell = start + ((db[pointers + 2 * i] << 8) | db[pointers + 2 * i + 1]);
                if (kind == 0x05)
                {
                    Walk(Be32(cell), records, depth + 1);
                }
                else if (kind == 0x0d)
                {
                    int at = cell;
                    long payload = Varint(db, ref at);
                    Varint(db, ref at);   // the row id
                    records.Add(ReadPayload(at, (int)payload));
                }
            }
            if (kind == 0x05) Walk(Be32(header + 8), records, depth + 1);
        }

        /// <summary>A cell's payload, following its overflow pages when it does not fit on the page.</summary>
        private byte[] ReadPayload(int at, int payload)
        {
            byte[] result = new byte[payload];
            int max = usable - 35;
            if (payload <= max)
            {
                Buffer.BlockCopy(db, at, result, 0, payload);
                return result;
            }
            int min = ((usable - 12) * 32 / 255) - 23;
            int local = min + ((payload - min) % (usable - 4));
            if (local > max) local = min;
            Buffer.BlockCopy(db, at, result, 0, local);
            int done = local;
            int next = Be32(at + local);
            while (done < payload && next > 0)
            {
                int page = Page(next);
                int take = Math.Min(usable - 4, payload - done);
                Buffer.BlockCopy(db, page + 4, result, done, take);
                done += take;
                next = Be32(page);
            }
            return result;
        }

        private static List<object> Columns(byte[] record)
        {
            List<object> values = new List<object>();
            int at = 0;
            int headerSize = (int)Varint(record, ref at);
            List<long> types = new List<long>();
            while (at < headerSize) types.Add(Varint(record, ref at));
            int data = headerSize;
            foreach (long t in types)
            {
                if (t == 0) { values.Add(null); continue; }
                if (t >= 1 && t <= 6)
                {
                    int[] widths = { 0, 1, 2, 3, 4, 6, 8 };
                    int width = widths[t];
                    long v = (record[data] & 0x80) != 0 ? -1 : 0;
                    for (int i = 0; i < width; i++) v = (v << 8) | record[data + i];
                    values.Add(v);
                    data += width;
                    continue;
                }
                if (t == 7) { values.Add(BitConverter.Int64BitsToDouble(BigEndian(record, data))); data += 8; continue; }
                if (t == 8) { values.Add(0L); continue; }
                if (t == 9) { values.Add(1L); continue; }
                int length = (int)((t - (t % 2 == 0 ? 12 : 13)) / 2);
                if (t % 2 == 1) values.Add(Encoding.UTF8.GetString(record, data, length));
                else values.Add(null);   // a blob: not needed here
                data += length;
            }
            return values;
        }

        private static long BigEndian(byte[] b, int at)
        {
            long v = 0;
            for (int i = 0; i < 8; i++) v = (v << 8) | b[at + i];
            return v;
        }

        /// <summary>The column names of a CREATE TABLE statement, in order.</summary>
        private static List<string> ColumnNames(string sql)
        {
            List<string> names = new List<string>();
            int open = sql.IndexOf('('), close = sql.LastIndexOf(')');
            if (open < 0 || close <= open) return names;
            string body = sql.Substring(open + 1, close - open - 1);
            int depth = 0, from = 0;
            List<string> parts = new List<string>();
            for (int i = 0; i <= body.Length; i++)
            {
                if (i == body.Length || (body[i] == ',' && depth == 0)) { parts.Add(body.Substring(from, i - from)); from = i + 1; continue; }
                if (body[i] == '(') depth++;
                else if (body[i] == ')') depth--;
            }
            foreach (string part in parts)
            {
                string p = part.Trim();
                if (p.Length == 0) continue;
                string word = p.Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0].Trim('"', '`', '[', ']');
                string upper = word.ToUpperInvariant();
                if (upper == "UNIQUE" || upper == "PRIMARY" || upper == "FOREIGN" || upper == "CHECK" || upper == "CONSTRAINT") continue;
                names.Add(word);
            }
            return names;
        }

        public List<Dictionary<string, object>> ReadTable(string table)
        {
            List<byte[]> master = new List<byte[]>();
            Walk(1, master, 0);
            int root = 0;
            List<string> names = null;
            foreach (byte[] record in master)
            {
                List<object> m = Columns(record);
                if (m.Count >= 5 && Convert.ToString(m[0]) == "table" && string.Equals(Convert.ToString(m[1]), table, StringComparison.OrdinalIgnoreCase))
                {
                    root = Convert.ToInt32(m[3]);
                    names = ColumnNames(Convert.ToString(m[4]));
                }
            }
            if (root == 0 || names == null) throw new InvalidDataException("gravity.db has no table '" + table + "'.");

            List<byte[]> records = new List<byte[]>();
            Walk(root, records, 0);
            List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
            foreach (byte[] record in records)
            {
                List<object> values = Columns(record);
                Dictionary<string, object> row = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < names.Count && i < values.Count; i++) row[names[i]] = values[i];
                rows.Add(row);
            }
            return rows;
        }
    }
}
