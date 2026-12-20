const fs=require("node:fs"),p=require("node:path"),assert=require("node:assert/strict")
const root=p.resolve(__dirname,"..")
const project="HaxVR",area="VR",expected=1
const read=file=>JSON.parse(fs.readFileSync(file,"utf8").replace(/^\uFEFF/,"")).$Value
const folder=p.join(root,"Mod",project), assets=p.join(folder,"Assets")
const vrg=read(p.join(folder,project+".vrgproj"))
assert.equal(vrg.Type,"Mod")
assert.equal(vrg.Name,project)
assert.deepEqual(vrg.ProjectDependencies.map(x=>x.Guid),["56dacb76-e25e-468a-9432-21964a9a0569"])
assert.equal(read(assets+".meta").InternalItems[0].DefinitionSetName,"World")
const ids=new Set([vrg.ProjectID.Guid])
const blocks=fs.readdirSync(assets,{withFileTypes:true}).filter(x=>x.isDirectory())
assert.equal(blocks.length,expected)
const labels=JSON.parse(fs.readFileSync(p.join(assets,project+".loc-texts"),"utf8"))
const group=read(p.join(assets,"VRCockpit","VRCockpit_Group.def"))
assert(labels[group.Name])
for(const {name} of blocks){
 const blockdir=p.join(assets,name)
 function load(part){
   const file=p.join(blockdir,name+"_"+part+(["Group","Kind"].includes(part)?".def":".partialdef"))
   const doc=read(file)
   const value=doc.Manipulator??doc
   assert.equal(value.Guid,read(file+".meta").AssetID)
   assert(!ids.has(value.Guid));ids.add(value.Guid)
   if(doc.Manipulator){
     assert.equal(doc.PartialDefinitionKind,"Copy")
     assert.notEqual(doc.BaseDefinition,value.Guid)
   }
   return value
 }
 const kind=load("Kind"),def=load("Block"),bind=load("Binding")
 const model=load("Model")
 assert.equal(JSON.parse(fs.readFileSync(p.join(blockdir,name+"_Model.partialdef"))).$Value.BaseDefinition,"ff31ff0e-dd46-418b-8120-a6f0cfc4e47c")
 assert(fs.readFileSync(p.join(root,"HaxVR/HaxVR.Client/Core/Render/Cabin.cs"),"utf8").includes(model.Guid))
 assert.equal(def.BlockKind,kind.Guid)
 assert.equal(def.UIData.Name,kind.Name)
 assert(labels[def.UIData.Name] && labels[kind.Description])
 assert.equal(kind.BlockGroups[0].Value,group.Guid)
 assert.equal(group.Subcategories[0].Value,"6d77d847-bc6c-460a-b9b3-c50295a3f301")
 for(const side of ["Server","Client"]){
   const prefab=load(side),comp=load(side+"Composition")
   const changes=comp.Components.Changed
   assert.equal(prefab._entity.Definition,comp.Guid)
   assert(changes.some(change=>change.Value.Definition===def.Guid && comp.Components.Keys[change.Index]))
   assert(changes.some(change=>change.Value.Definition===model.Guid && comp.Components.Keys[change.Index]))
   if(side==="Server")assert.equal(bind.ServerComposite,comp.Guid)
   else assert.equal(bind.ClientPrefab,prefab.Guid)
 }
 console.log("PASS",name,"menu, block, binding, models")
}

