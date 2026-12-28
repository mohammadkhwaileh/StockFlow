import assert from 'node:assert/strict';
const base='http://127.0.0.1:'+process.argv[2]+'/api/';
let token='';
const req=(p,data)=>fetch(base+p,{method:data?'POST':'GET',headers:{'Content-Type':'application/json',Authorization:'Bearer '+token,'X-Portfolio':'demo'},body:JSON.stringify(data)});
const sign=async loginName=>{
 const r=await req('login',{loginName,password:'Portfolio!26'});assert.equal(r.status,200);
 token=(await r.json()).token;
};
const db=async()=>{const r=await req('workspace');assert.equal(r.status,200);return r.json()};
const act=async(data,status=200)=>{
 const r=await req('commands',data);const result=await r.text();
 assert.equal(r.status,status,data.action+' '+result.slice(0,200));return JSON.parse(result).id;
}
assert.equal((await req('workspace')).status,401);
const suffix=Date.now();
const day=new Date(Date.now()+14*864e5).toISOString().slice(0,10);
await sign('admin');
const productId=await act({action:'Product',name:'Test item',kind:'Test',detail:'T'+suffix,price:50,cost:20});
const state=await db();
const [w,w2]=state.warehouses;
const order={warehouseId:w.id,productId,units:5,contactId:state.contacts.find(c=>c.kind==='Customer').id};
await act({...order,action:'Sale'},409);
await act({...order,action:'Purchase',contactId:state.contacts.find(c=>c.kind==='Supplier').id,paid:100});
const attempts=await Promise.all([1,2].map(()=>req('commands',{...order,action:'Sale'})));
assert.deepEqual(attempts.map(x=>x.status).sort(),[200,409]);
const sale=(await attempts.find(x=>x.ok).json()).id;
await act({action:'Pay',id:sale,paid:251},409);
await act({action:'Pay',id:sale,paid:250});
await act({action:'Return',id:sale,units:2});
await act({action:'Return',id:sale,units:4},409);
await act({...order,action:'Transfer',units:2,destination:w2.id});
const final=await db();
assert.equal(final.balances.find(b=>b.warehouseId===w2.id&&b.productId===productId).units,2);
await sign('sales');await act({action:'Warehouse',name:'No access',detail:'Demo'},409);
assert.equal((await db()).users.length,0);
console.log('StockFlow ledger, concurrency, returns, permission checks passed');
