'use strict';
// Node 22.13+ host check. Only the disposable Java fixture is read, never a live DB.
const { DatabaseSync } = require('node:sqlite');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { createHash, pbkdf2Sync } = require('node:crypto');
const src = path.resolve(__dirname, '../src/com/melodiumhouse/deathhandlite');
const career = fs.readFileSync(path.join(src,'Careers.java'),'utf8');
const transfer = fs.readFileSync(path.join(src,'SaveTransfer.java'),'utf8');
const tableSource = transfer.split('String[][] TABLES={')[1].split('};')[0];
const names = [...tableSource.matchAll(/\{("[^\n}]+)\}/g)].map(m=>JSON.parse('['+m[1]+']'));
assert.equal(names.length,10);
for (const variant of ['android','returned']) {
    const bytes = fs.readFileSync(path.join(process.argv[2],variant+'.dhlsave'));
    const header = Buffer.from('DeathHandLite.Windows.Rust.1\n');
    assert.deepEqual(bytes.subarray(0,header.length),header);
    assert.deepEqual(createHash('sha256').update(bytes.subarray(header.length,-33)).digest(),bytes.subarray(-32));
    const start = header.length+1+bytes[header.length]+8;
    const json = JSON.parse(bytes.subarray(start,-33).toString());
    assert.deepEqual(Object.keys(json.tables),names.map(([t])=>t));
    const db = new DatabaseSync(':memory:');
    db.exec('PRAGMA foreign_keys=ON');
    for (const [,sql] of career.matchAll(/d\.execSQL\("(CREATE [^"]+)"\);/g)) db.exec(sql);
    const extra = JSON.parse('['+career.match(/String\[\]\{("rule INTEGER"[^}]+)\}/)[1]+']');
    for(const field of extra) db.exec('ALTER TABLE run ADD COLUMN '+field);
    db.exec('BEGIN');
    for (const [table,...columns] of names) {
        const insert = db.prepare('INSERT INTO '+table+' ('+columns.join(',')+') VALUES ('+columns.map(()=>'?').join(',')+')');
        for (const row of json.tables[table]) insert.run(...row.map((v,i)=>v && ['pin','salt'].includes(columns[i])?Buffer.from(v,'base64'):v));
    }
    const cols=JSON.parse('['+transfer.match(/String\[\] DETAIL=\{([^}]+)\}/)[1]+']');
    const insertDetail=db.prepare('INSERT INTO run_detail ('+cols.join(',')+') VALUES ('+cols.map(()=>'?').join(',')+')');
    for(const row of json.runDetails)insertDetail.run(...row);
    db.exec('COMMIT');
    const get = (sql,...args)=>db.prepare(sql).get(...args);
    assert.equal(get('SELECT count(*) n FROM person WHERE bot=0').n,2);
    const a = get("SELECT * FROM person WHERE name='Nova'");
    assert.equal(a.points,143);
    assert.equal(a.gold,120000007);
    assert.deepEqual(Buffer.from(a.pin),pbkdf2Sync('0123',a.salt,120000,32,'sha256'));
    assert.equal(get('SELECT minted-pool-(SELECT sum(gold) FROM person) n FROM chain').n,0);
    assert.equal(get('SELECT count(*) n FROM miner JOIN listing ON listing.asset=miner.id AND listing.p=miner.p').n,1);
    assert.equal(get("SELECT serial FROM card JOIN listing ON listing.p=card.p AND listing.asset='card:'||kind||':'||serial").serial,3);
    assert.equal(get("SELECT utc FROM run_action JOIN person ON p=id WHERE name='Ray' AND match='abc'").utc,1799999999111);
    assert.equal(get("SELECT count(*) n FROM run_action WHERE match='partial'").n,1);
    if(variant==='returned'){
        assert.equal(get("SELECT count(*) n FROM run WHERE id='left'").n,0);
        const events=db.prepare("SELECT name,utc,tick,kind,detail FROM run_action JOIN person ON p=id WHERE match='left' ORDER BY utc").all();
        assert.deepEqual(events.map(e=>[e.name,e.utc,e.tick,e.kind]),[
            ['Ray',1800000000017,17,'shot'],
            ['Nova',1800000000033,33,'jump'],
            ['Ray',1800000000050,50,'reload_started']
        ]);
        assert.equal(JSON.parse(events[0].detail).hit,false);
        assert.equal(JSON.parse(events[2].detail).detail,'bunker_pistol');
    }
    assert.equal(get('SELECT count(*) n FROM run').n,3);
    const query=career.split('Cursor history(')[1].split('Cursor ledgerHistory(')[0];
    const history=db.prepare([...query.matchAll(/"([^"]+)"/g)].map(m=>m[1]).join(''));
    const ray=get("SELECT id FROM person WHERE name='Ray'").id;
    // Import undo is private metadata, not another portable table. The
    // journal must outlive SQL rollback, but disappear on a complete commit.
    assert(!names.some(([table])=>table==='import_undo'));
    db.exec("INSERT INTO import_undo(kind) VALUES('begin')");
    db.prepare(transfer.match(/compileStatement\(\s*"(INSERT INTO import_undo[^"]+)"/)[1]).run('sensitivity','float','1.7');
    const originalXp=get('SELECT xp FROM person WHERE id=?',ray).xp;
    db.exec('BEGIN');
    db.prepare('UPDATE person SET xp=0 WHERE id=?').run(ray);
    db.exec('DELETE FROM import_undo');
    db.exec('ROLLBACK');
    assert.equal(get('SELECT xp FROM person WHERE id=?',ray).xp,originalXp);
    assert.equal(get('SELECT count(*) n FROM import_undo').n,2);
    assert.equal(get("SELECT v FROM import_undo WHERE k='sensitivity'").v,'1.7');
    db.exec('BEGIN');
    db.exec('DELETE FROM import_undo');
    db.exec('COMMIT');
    assert.equal(get('SELECT count(*) n FROM import_undo').n,0);
    const insertPeak=db.prepare(transfer.match(/d\.execSQL\("(INSERT INTO prior_bests[^"]+)"/)[1]);
    insertPeak.run(a.id,json.settings['portable:'+a.id+':bestScore'],json.settings['portable:'+a.id+':bestWave']);
    const summary=career.split('Cursor summary(')[1].split('private static String standings(')[0];
    const querySummary=db.prepare([...summary.matchAll(/"([^"]+)"/g)].map(m=>m[1]).join(''));
    const peaks=id=>Object.values(querySummary.get(id,id,id,id,id)).slice(1,3);
    assert.deepEqual(peaks(a.id),[8000,23]);
    assert.deepEqual(peaks(ray),[30,1]);
    db.exec('BEGIN');
    db.prepare('UPDATE run SET score=8200,wave=25 WHERE p=?').run(a.id);
    assert.deepEqual(peaks(a.id),[8200,25]);
    db.exec('ROLLBACK');
    // Exercise the actual mobile ledger projection on both round-trip variants.
    const ledgerSql=career.match(/Cursor ledgerHistory\([^{]+\{\s*return rows\("([^"]+)"/)[1];
    const ledger=db.prepare(ledgerSql);
    const receipt=ledger.get(75,11,0);
    assert.equal(receipt.id,75);
    assert.equal(receipt.name,'Ray');
    assert.equal(receipt.units,2);
    db.exec('BEGIN');
    const post=db.prepare('INSERT INTO ledger VALUES(?,?,?,?,?,?)');
    post.run(90,null,'Adjustment',-1,null,null);
    post.run(85,a.id,'Mining',200000000,41,3);
    const batch=ledger.all(90,11,0);
    assert.deepEqual(batch.map(row=>row.id),[90,85,75]);
    assert.deepEqual(Object.values(batch[0]),['System','Adjustment',-1,null,null,90]);
    assert.deepEqual(Object.values(batch[1]),['Nova','Mining',200000000,41,3,85]);
    assert.equal(ledger.get(75,11,0).id,75);
    db.exec('ROLLBACK');
    const matches=history.all(ray,11,0);
    assert.equal(matches.length,1);
    assert.equal(matches[0].id,'abc');
    assert.equal(matches[0].team,1);
    assert.equal(matches[0].shots,1);
    assert.equal(matches[0].earned,55);
    assert.equal(matches[0].taken100,9600);
    assert.equal(matches[0].dealt100,null);
    assert.equal(matches[0].revives,0);
    const first=history.get(a.id,11,0);
    assert.equal(first.elapsedMs,122930);
    assert.equal(first.dealt100,4375);
    assert.equal(first.healed100,4570);
    assert.equal(first.earned,350);
    assert.equal(history.get(a.id,11,0).shots,0);
    assert.equal(history.get(get('SELECT id FROM person WHERE bot=1 AND xp=220').id,11,0).shots,null);
    assert.equal(history.all(ray,11,1).length,0);
    // Exercise the current Android finish statement independently of import.
    const [,finish,args]=career.match(/d\.execSQL\("(INSERT INTO run_detail[^"]+)",\s+new Object\[\]\{([^}]+)\}/);
    const input={match:'abc','r.id':ray,earned:55,'r.elapsedMs':1234,'r.dealt100':8475,'r.taken100':1225,
        'r.downs':2,'r.revives':1,'r.heals':3,'r.healed100':5234,'r.wavesSurvived':1};
    db.exec('BEGIN');
    db.prepare('DELETE FROM run_detail WHERE id=? AND p=?').run('abc',ray);
    db.prepare(finish).run(...args.split(',').map(k=>input[k.trim()]));
    const refreshed=history.get(ray,11,0);
    for(const key of cols.slice(2))assert.equal(refreshed[key],input['r.'+key]??input[key],key);
    db.exec('ROLLBACK');
    db.exec('BEGIN');
    db.prepare('DELETE FROM run WHERE p=?').run(ray);
    assert.equal(get('SELECT count(*) n FROM run_detail').n,1);
    assert.throws(()=>insertDetail.run(...json.runDetails[1]),/FOREIGN KEY/);
    db.exec('ROLLBACK');
    assert.equal(history.get(ray,11,0).earned,55);
    assert.equal(json.settings['class:'+a.id+':1:dm:2:optic13'],true);
    // Exercise the shipped uniqueness constraint, not JS locale folding.
    db.exec('BEGIN');
    const add=db.prepare('INSERT INTO person(name,bot) VALUES(?,0)');
    add.run('\u00c9va');
    add.run('\u00e9va');
    assert.throws(()=>add.run('\u00c9VA'),/UNIQUE constraint/);
    db.exec('ROLLBACK');
    db.close();
    console.log('PASS '+variant+' Android schema, PIN, wallet conservation, listings, profile count and event ownership');
}
