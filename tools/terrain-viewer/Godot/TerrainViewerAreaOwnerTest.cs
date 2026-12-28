using System.Reflection;
using Arcanum.Data.Area;
using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;
using Arcanum.World.Tests;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    private static async Task AssertAreaOwnerAsync(Node host)
    {
        using var fixture=new AreaOwnerFixture();
        var snapshot=fixture.Owner.LoadStrict(); var plan=AreaScenePlan.Create(snapshot);
        // Invoke the internal production stage without exposing a fixture
        // admission API to ordinary callers or substituting frame decoding.
        var copy=typeof(TerrainLoadCoordinator).Assembly.GetType("Arcanum.World.AreaLoadOperation")!
            .GetMethod("CopyFrames",BindingFlags.NonPublic|BindingFlags.Static)!;
        var frames=(IReadOnlyDictionary<AreaFrameKey,DecodedAreaFrame>)copy.Invoke(null,
            [fixture.Owner,snapshot,plan,CancellationToken.None,2444,81853096L,null])!;
        if(plan.Commands.Count!=16389 || plan.Commands.Select(c=>c.Visual).Distinct().Count()!=16389
            || frames.Count!=2 || frames.Values.Sum(f=>(long)f.Rgba.Length)!=94720)
            throw new InvalidOperationException("AREA_OWNER_COVERAGE");
        fixture.Owner.Dispose();
        // Disposal intentionally releases retained metadata reservations; pans
        // must be compared with that settled state, not the pre-disposal hold.
        var usage=fixture.Owner.Usage;
        if(fixture.Streams.Values.Any(s=>s.DisposeCount!=1)) throw new InvalidOperationException("AREA_OWNER_TRANSFERRED_HANDLES");
        // Exact visible residency is asserted below: no LRU retention.
        using var cache=new TerrainTextureCache { AreaRetainFrames = 0 };
        var actor=SyntheticActorFixture.Create(area: true);
        cache.UploadActor(actor.Result.ActorTextures);
        var viewport=new SubViewport { Size=new(480,400),TransparentBg=true,RenderTargetUpdateMode=SubViewport.UpdateMode.Always };
        var canvas=new TerrainCanvas(); viewport.AddChild(canvas); host.AddChild(viewport);
        var views=0; var samples=0; var compared=0;
        async Task Settle()
        {
            await host.ToSignal(host.GetTree(),SceneTree.SignalName.ProcessFrame);
            await host.ToSignal(host.GetTree(),SceneTree.SignalName.ProcessFrame);
            await host.ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        }
        void Pixel(Image image,float zoom,Vector2 origin,int x,int y,string winner)
        {
            var sx=(int)MathF.Floor(origin.X+x*zoom); var sy=(int)MathF.Floor(origin.Y+y*zoom);
            if(image.GetSize()!=new Vector2I(480,400) || sx<0 || sy<0 || sx>=480 || sy>=400)
                throw new InvalidOperationException("AREA_OWNER_ACTUAL_VIEWPORT");
            var rgba=winner switch { "tile"=>(10,20,200,255),"right"=>(18,197,71,255),_=>(231,37,19,255) };
            try { AssertPixel(image,sx,sy,(byte)rgba.Item1,(byte)rgba.Item2,(byte)rgba.Item3,(byte)rgba.Item4); }
            catch(Exception error) { throw new InvalidOperationException($"AREA_OWNER_PIXEL world={x}/{y} screen={sx}/{sy} winner={winner}",error); }
            samples++;
        }
        // The whole readback with terrain chunks must equal the per-command readback.
        async Task SameAsPerCommand(string view,int level)
        {
            if(canvas.AreaChunkCount==0 || canvas.AreaChunkLevel!=level)
                throw new InvalidOperationException($"AREA_OWNER_CHUNK_LEVEL {view} chunks={canvas.AreaChunkCount} level={canvas.AreaChunkLevel}");
            byte[] chunkedPixels; using(var image=viewport.GetTexture().GetImage()) chunkedPixels=image.GetData();
            canvas.AreaTerrainChunksEnabled=false; await Settle();
            byte[] commandPixels; using(var image=viewport.GetTexture().GetImage()) commandPixels=image.GetData();
            canvas.AreaTerrainChunksEnabled=true; await Settle();
            if(chunkedPixels.Length!=commandPixels.Length) throw new InvalidOperationException($"AREA_OWNER_CHUNK_READBACK {view}");
            var opaque=0;
            for(var i=0;i<chunkedPixels.Length;i++)
            {
                if(chunkedPixels[i]!=commandPixels[i]) throw new InvalidOperationException($"AREA_OWNER_CHUNK_PIXEL {view} byte={i}");
                if(i%4==3 && chunkedPixels[i]==255) opaque++;
            }
            if(opaque<1000) throw new InvalidOperationException($"AREA_OWNER_CHUNK_EMPTY {view}");
            compared++;
        }
        try
        {
            canvas.SetActorVisibilityForReadback(false);
            // Every view twice: terrain as pre-composed chunks (production default) and
            // per command. Both must show the same frozen pixels.
            foreach(var chunked in new[]{true,false})
            foreach(var zoom in new[]{.5f,1f,2f})
            foreach(var pan in new[]{Vector2.Zero,new Vector2(13,-11),new Vector2(-17,9)})
            {
                var origin=(zoom==.5f?new Vector2(59.75f,100.25f):new Vector2(60,100))+pan-new Vector2(0,2520*zoom);
                viewport.CanvasTransform=new Transform2D(0,new(zoom,zoom),0,origin);
                canvas.AreaTerrainChunksEnabled=chunked;
                canvas.PublishArea(plan,frames,actor.Result.ActorPlan!,actor.Input,cache);
                canvas.SetStaticVisibilityForReadback(true); await Settle();
                if(canvas.AreaVisibleCommands.Select(c=>c.Visual).Distinct().Count()!=canvas.AreaVisibleCount
                    || canvas.AreaVisibleCount+canvas.AreaCulledCount!=16389 || (canvas.AreaChunkCount>0)!=chunked
                    || cache.AreaCount!=(chunked?1:2))
                    throw new InvalidOperationException("AREA_OWNER_VISIBLE_RECONCILIATION");
                if(chunked) await SameAsPerCommand($"zoom {zoom} pan {pan}",0);
                using(var image=viewport.GetTexture().GetImage())
                {
                    // Frozen world points around independently calculated X/Y
                    // seams and corner; never computed from submitted rectangles.
                    Pixel(image,zoom,origin,-20,2520,"tile"); Pixel(image,zoom,origin,0,2545,"tile");
                    Pixel(image,zoom,origin,50,2528,"tile");
                    Pixel(image,zoom,origin,20,2540,"left");
                    Pixel(image,zoom,origin,80,2580,"left");
                    Pixel(image,zoom,origin,160,2580,"right");
                    Pixel(image,zoom,origin,190,2580,"right");
                }
                // Hide only bodies: the opaque terrain under each winning body
                // must actually be present, not a background/nonempty-view proxy.
                canvas.SetStaticVisibilityForReadback(false); await Settle();
                using(var image=viewport.GetTexture().GetImage())
                {
                    Pixel(image,zoom,origin,20,2540,"tile");
                    Pixel(image,zoom,origin,80,2580,"tile");
                    Pixel(image,zoom,origin,160,2580,"tile");
                    Pixel(image,zoom,origin,190,2580,"tile");
                }
                canvas.SetStaticVisibilityForReadback(true); await Settle();
                using(var image=viewport.GetTexture().GetImage()) Pixel(image,zoom,origin,80,2580,"left");
                views++;
            }
            // Decimated chunk levels need an integer raster origin at zoom 2^-k.
            foreach(var (zoom,level) in new[]{(.5f,1),(.25f,2),(.125f,3)})
            foreach(var pan in new[]{Vector2.Zero,new Vector2(7,-5)})
            {
                viewport.CanvasTransform=new Transform2D(0,new(zoom,zoom),0,new Vector2(240,200)+pan-new Vector2(0,MathF.Round(2520*zoom)));
                canvas.AreaTerrainChunksEnabled=true;
                canvas.PublishArea(plan,frames,actor.Result.ActorPlan!,actor.Input,cache); await Settle();
                await SameAsPerCommand($"decimated zoom {zoom} pan {pan}",level);
                views++;
            }
            // ARC-RENDER-010: under ambient lighting a single-channel chunk is tinted like its
            // per-command terrain (identical readback), and so (ARC-RENDER-3438) is a mixed chunk,
            // drawn as one layer per channel. Fixture terrain words have type bit 0 (indoor).
            var channels=AreaAmbientPolicy.Channels(snapshot,plan);
            if(plan.Commands.Where(c=>c.Identity is null).Any(c=>channels[c.Visual]!=AreaAmbientChannel.Indoor))
                throw new InvalidOperationException("AREA_OWNER_LIGHT_CHANNELS");
            var pair=new Arcanum.Data.Lighting.AmbientPair(new(200,180,120),new(90,140,230));
            foreach(var (zoom,level) in new[]{(1f,0),(.5f,1),(1.5f,0)})
            {
                var origin=new Vector2(60,100)-new Vector2(0,MathF.Round(2520*zoom));
                viewport.CanvasTransform=new Transform2D(0,new(zoom,zoom),0,origin);
                canvas.AreaTerrainChunksEnabled=true; canvas.SetStaticVisibilityForReadback(false);
                canvas.SetAreaAmbient(new(pair,channels));
                canvas.PublishArea(plan,frames,actor.Result.ActorPlan!,actor.Input,cache); await Settle();
                await SameAsPerCommand($"lit zoom {zoom}",level);
                if(zoom==1f)
                    using(var image=viewport.GetTexture().GetImage())
                    {
                        // Tile source (10,20,200) x indoor (90,140,230)/255, hand-computed: (3.5,11.0,180.4).
                        var p=image.GetPixel((int)MathF.Floor(origin.X-20),(int)MathF.Floor(origin.Y+2520));
                        var lit=((int)Math.Round(p.R*255),(int)Math.Round(p.G*255),(int)Math.Round(p.B*255));
                        if(Math.Abs(lit.Item1-4)>1 || Math.Abs(lit.Item2-11)>1 || Math.Abs(lit.Item3-180)>1)
                            throw new InvalidOperationException($"AREA_OWNER_LIT_TILE {lit}");
                        samples++;
                    }
                // Two channel tables in turn: the second swaps every tile's channel, so a layer kept from the first would show.
                foreach(var parity in new[]{1,0})
                {
                    var mixed=new Dictionary<AreaVisualKey,AreaAmbientChannel>(channels);
                    foreach(var command in plan.Commands.Where(c=>c.Identity is null).Where((_,i)=>i%2==parity)) mixed[command.Visual]=AreaAmbientChannel.Outdoor;
                    canvas.SetAreaAmbient(new(pair,mixed)); await Settle();
                    if(!canvas.AreaChunkSplit || canvas.AreaChunkItemCount<=canvas.AreaChunkCount)
                        throw new InvalidOperationException($"AREA_OWNER_MIXED_CHUNK_LAYERS zoom {zoom} chunks={canvas.AreaChunkCount} items={canvas.AreaChunkItemCount}");
                    await SameAsPerCommand($"mixed {parity} zoom {zoom}",level);
                }
                canvas.SetAreaAmbient(null); canvas.SetStaticVisibilityForReadback(true); await Settle();
                views++;
            }
            // ARC-RENDER-3451: the relit ground takes its normals from the neighbours across a chunk border and a channel-layer border. The reference is the
            // same ground as one texture with no border inside the view; the chunks, whole and as channel layers, must give its pixels byte for byte.
            var grain=frames.ToDictionary(pair=>pair.Key,pair=>
            {
                // The fixture's frames are flat colours, whose normals are flat anyway: give every opaque texel its own brightness.
                var rgba=(byte[])pair.Value.Rgba.Clone();
                for(var at=0;at<rgba.Length;at+=4)
                    if(rgba[at+3]==255) for(var c=0;c<3;c++) rgba[at+c]=(byte)(60+(at/4*37+at/4/pair.Value.Width*91)%160);
                return pair.Value with { Rgba=rgba };
            });
            var seamViews=await AssertRelitGroundSeamsAsync(viewport,canvas,Settle,plan,grain,actor,cache,channels);
            views+=seamViews;
            var hdViews=await AssertHdMixedChunksAsync(viewport,canvas,Settle,plan,grain,actor,cache,channels);
            views+=hdViews;
            canvas.AreaTerrainChunksEnabled=true; canvas.SetStaticVisibilityForReadback(true);
            // B's logical center anchor (9,2547) is left of this world view.
            // Its selected canopy still covers the literal sample (20,2540).
            viewport.CanvasTransform=new Transform2D(0,Vector2.One,0,new(-15,-2400));
            canvas.PublishArea(plan,frames,actor.Result.ActorPlan!,actor.Input,cache); await Settle();
            if(!canvas.AreaVisibleCommands.Any(c=>c.Identity?.Sector==86570436013L))
                throw new InvalidOperationException("AREA_OWNER_OFFSCREEN_ANCHOR_CULL");
            using(var image=viewport.GetTexture().GetImage()) Pixel(image,1,new(-15,-2400),20,2540,"left");
            views++;
            if(fixture.Owner.Usage!=usage || fixture.Streams.Values.Any(s=>s.DisposeCount!=1))
                throw new InvalidOperationException("AREA_OWNER_PAN_REDECODE");
            GD.Print($"ARC-RENDER-007 owner fixture PASS sectors=4 terrain=16384 bodies=5 commands=16389 frames=2 cpuBytes=94720 views={views} samples={samples} chunkReadbacks={compared} relitSeamViews={seamViews} hdLayerViews={hdViews} viewport=480x400 mainViewport={host.GetViewport().GetVisibleRect().Size}; disposed-provider pans no re-decode; original parity NOT_VERIFIED");
        }
        finally
        {
            canvas.ClearScene(); viewport.Free(); cache.Dispose();
            if(cache.CreatedCount!=cache.DisposedCount || cache.AreaCount!=0)
                throw new InvalidOperationException("AREA_OWNER_TEXTURE_OWNERSHIP");
        }
    }

    // ARC-RENDER-3452: a mixed chunk takes the pack's whole HD chunk, one item a channel. With a nearest pack the HD readback is the Legacy
    // one (each texel in its channel's light); with a pack that differs from Legacy inside the texel and has a soft edge, two channels of
    // one colour give the bytes of the same ground as uniform chunks, plain and relit.
    private static async Task<int> AssertHdMixedChunksAsync(SubViewport viewport,TerrainCanvas canvas,Func<Task> settle,AreaScenePlan plan,
        IReadOnlyDictionary<AreaFrameKey,DecodedAreaFrame> frames,SyntheticActor actor,TerrainTextureCache cache,
        IReadOnlyDictionary<AreaVisualKey,AreaAmbientChannel> channels)
    {
        var terrain=AreaTerrainChunks.TryCreate(plan,frames) ?? throw new InvalidOperationException("AREA_OWNER_HD_CHUNKS");
        var mixed=new Dictionary<AreaVisualKey,AreaAmbientChannel>(channels);
        foreach(var command in plan.Commands.Where(c=>c.Identity is null).Where((_,i)=>i%2==0)) mixed[command.Visual]=AreaAmbientChannel.Outdoor;
        var lamp=new Arcanum.Data.Lighting.AmbientColor(90,140,230);
        var same=new Arcanum.Data.Lighting.AmbientPair(lamp,lamp);
        var two=new Arcanum.Data.Lighting.AmbientPair(new(200,180,120),lamp);
        // The view is on the edge of the ground, where a soft edge lies outside every channel's texels.
        var edge=default(Vector2?);
        foreach(var chunk in terrain.Chunks.OrderBy(c=>c.Y).ThenBy(c=>c.X))
        {
            var rgba=terrain.Compose(chunk,0); const int side=AreaTerrainChunks.ChunkSize;
            for(var x=side/4;x<side*3/4 && edge is null;x++)
            for(var y=side/4;y<side*3/4 && edge is null;y++)
                if(rgba[(y*side+x)*4+3]==0 && rgba[(y*side+x+1)*4+3]==255) edge=new Vector2(chunk.X*side+x,chunk.Y*side+y);
            if(edge is not null) break;
        }
        if(edge is not { } at) throw new InvalidOperationException("AREA_OWNER_HD_NO_EDGE");
        var packChunks=terrain.Intersecting(at.X-1500,at.Y-1500,3000,3000).Select(chunk=>HdNearestPack.Chunk(terrain,chunk)).ToArray();
        var root=ViewerAutomatedStorage.TempFolder("arc-hd-layers-");
        var sources=new List<HdFrameSource>();
        var wasMode=AreaRelight.DeveloperMode; var wasStrength=AreaRelight.Strength; var wasTuning=AreaRelight.Tuning; var wasSprites=canvas.WorldSpritesFromPack;
        var budget=HdDeviceBudget.Ceiling(4);
        var views=0;
        byte[] Read() { using var image=viewport.GetTexture().GetImage(); return image.GetData(); }
        static int Differing(byte[] a,byte[] b) => Enumerable.Range(0,a.Length/4).Count(i=>!a.AsSpan(i*4,4).SequenceEqual(b.AsSpan(i*4,4)));
        HdFrameSource Source(string id,int tintColumn,byte fringe)
        {
            var open=HdPack.Open(HdNearestPack.Write(System.IO.Path.Combine(root,id),id,4,packChunks,tintColumn:tintColumn,tint:0x60,fringe:fringe));
            if(open.Status!=HdPackOpenStatus.Opened) throw new InvalidOperationException("AREA_OWNER_HD_PACK "+open.Status);
            var source=new HdFrameSource(open.Pack); sources.Add(source); return source;
        }
        async Task<byte[]> Hd(HdFrameSource source,AreaAmbientView view,bool split)
        {
            canvas.SetAreaAmbient(view); canvas.SetVisualProfile(VisualProfile.Hd,source,budget); await settle();
            for(var i=0;i<600 && (source.PendingCount>0 || canvas.AreaHdStats[HdFallbackReason.Pending]>0);i++) await settle();
            await settle();
            // Every chunk item draws HD; a mixed view has more items than chunks and the same HD chunks.
            if(canvas.AreaChunkSplit!=split || canvas.AreaHdStats.Fallback!=0 || canvas.AreaHdStats.Hd!=canvas.AreaChunkItemCount
                || canvas.HdTerrainVisibleCount!=canvas.AreaChunkCount || canvas.AreaChunkCount==0 || split!=(canvas.AreaChunkItemCount>canvas.AreaChunkCount))
                throw new InvalidOperationException($"AREA_OWNER_HD_LAYER_BINDING split={canvas.AreaChunkSplit} chunks={canvas.AreaChunkCount} items={canvas.AreaChunkItemCount} hdChunks={canvas.HdTerrainVisibleCount} {canvas.AreaHdStats.Format()}");
            return Read();
        }
        async Task<byte[]> Legacy(AreaAmbientView view)
        {
            canvas.SetAreaAmbient(view); canvas.SetVisualProfile(VisualProfile.Legacy,null); await settle();
            return Read();
        }
        try
        {
            canvas.SetStaticVisibilityForReadback(false); canvas.AreaTerrainChunksEnabled=true; canvas.WorldSpritesFromPack=true;
            var nearest=Source("nearest",-1,0);
            // Column 2 of each 4x4 block is the one sampled at zoom 1.
            var soft=Source("soft",2,100);
            foreach(var zoom in new[]{1f,1.5f})
            {
                viewport.CanvasTransform=new Transform2D(0,new(zoom,zoom),0,((Vector2)viewport.Size/2-at*zoom).Round());
                canvas.SetAreaAmbient(new(two,mixed)); canvas.PublishArea(plan,frames,actor.Result.ActorPlan!,actor.Input,cache);
                var legacy=await Legacy(new(two,mixed));
                var identity=Differing(legacy,await Hd(nearest,new(two,mixed),true));
                if(identity!=0) throw new InvalidOperationException($"AREA_OWNER_HD_LAYER_IDENTITY zoom {zoom} differing={identity}");
                if(Differing(legacy,await Legacy(new(two,mixed)))!=0) throw new InvalidOperationException("AREA_OWNER_HD_LAYER_BACK");
                foreach(var relit in new[]{false,true})
                {
                    AreaRelight.Extra.Clear(); AreaRelight.OnlyExtra=relit; AreaRelight.Strength=relit?1.6f:wasStrength; AreaRelight.Tuning=relit?RelitTuning.Experiment:wasTuning;
                    if(relit) AreaRelight.Extra.Add(new AreaRelight.Light(at.X-150,at.Y-90,1200f,new Color(1f,.8f,.6f)));
                    AreaRelight.SetMode(relit?AreaRelight.Mode.Add:wasMode);
                    canvas.RefreshRelight();
                    var uniform=await Hd(soft,new(same,channels),false);
                    var layers=await Hd(soft,new(same,mixed),true);
                    var differing=Differing(uniform,layers);
                    var again=Differing(uniform,await Hd(soft,new(same,channels),false));
                    // The soft pack is not the Legacy ground, and its edge reaches past it.
                    var plain=await Legacy(new(same,channels));
                    var changed=Differing(uniform,plain);
                    var beyond=Enumerable.Range(0,plain.Length/4).Count(i=>plain[i*4+3]==0 && uniform[i*4+3]!=0);
                    GD.Print($"ARC-RENDER-3452 HD mixed chunks zoom={zoom} relit={relit} nearestVsLegacy={identity} layersVsUniform={differing} packVsLegacy={changed} softEdgePixels={beyond}");
                    if(changed<1000 || beyond==0) throw new InvalidOperationException("AREA_OWNER_HD_LAYER_VACUOUS");
                    if(differing!=0 || again!=0) throw new InvalidOperationException($"AREA_OWNER_HD_LAYER_PIXELS zoom {zoom} relit={relit} layers={differing} again={again}");
                    views++;
                }
                // The nearest identity of the next zoom is plain: HD chunks hold no apron, so relit they differ from Legacy at borders.
                AreaRelight.Extra.Clear(); AreaRelight.OnlyExtra=false; AreaRelight.Strength=wasStrength; AreaRelight.Tuning=wasTuning; AreaRelight.SetMode(wasMode); canvas.RefreshRelight();
            }
        }
        finally
        {
            AreaRelight.Extra.Clear(); AreaRelight.OnlyExtra=false; AreaRelight.Strength=wasStrength; AreaRelight.Tuning=wasTuning; AreaRelight.SetMode(wasMode);
            canvas.SetVisualProfile(VisualProfile.Legacy,null); canvas.WorldSpritesFromPack=wasSprites; canvas.SetAreaAmbient(null); canvas.RefreshRelight();
            foreach(var source in sources) source.Dispose();
            System.IO.Directory.Delete(root,true);
            await settle();
        }
        return views;
    }

    private static async Task<int> AssertRelitGroundSeamsAsync(SubViewport viewport,TerrainCanvas canvas,Func<Task> settle,AreaScenePlan plan,
        IReadOnlyDictionary<AreaFrameKey,DecodedAreaFrame> frames,SyntheticActor actor,TerrainTextureCache cache,
        IReadOnlyDictionary<AreaVisualKey,AreaAmbientChannel> channels)
    {
        var wasMode=AreaRelight.DeveloperMode; var wasStrength=AreaRelight.Strength; var wasTuning=AreaRelight.Tuning;
        var lamp=new Arcanum.Data.Lighting.AmbientColor(90,140,230);
        var same=new Arcanum.Data.Lighting.AmbientPair(lamp,lamp); // both channels one colour, so only the layer border itself could show
        var mixed=new Dictionary<AreaVisualKey,AreaAmbientChannel>(channels);
        foreach(var command in plan.Commands.Where(c=>c.Identity is null).Where((_,i)=>i%2==0)) mixed[command.Visual]=AreaAmbientChannel.Outdoor;
        var chunks=AreaTerrainChunks.TryCreate(plan,frames) ?? throw new InvalidOperationException("AREA_OWNER_RELIT_SEAM_CHUNKS");
        var views=0;
        byte[] Read() { using var image=viewport.GetTexture().GetImage(); return image.GetData(); }
        static int Differing(byte[] a,byte[] b) => Enumerable.Range(0,a.Length/4).Count(i=>!a.AsSpan(i*4,4).SequenceEqual(b.AsSpan(i*4,4)));
        void Apron(bool on)
        {
            foreach(var item in canvas.GetChildren().OfType<AreaDrawItem>().Where(item=>item.Visible && item.TexturePad>0))
            { ((ShaderMaterial)item.Material).SetShaderParameter("relight_apron",on); item.QueueRedraw(); }
        }
        try
        {
            canvas.SetStaticVisibilityForReadback(false);
            AreaRelight.Extra.Clear(); AreaRelight.OnlyExtra=true; AreaRelight.Strength=1.6f; AreaRelight.Tuning=RelitTuning.Experiment with { Ground=new(1f,1f,1f,0f,RelitSurface.MaxReach) }; // the widest neighbourhood the look can read
            foreach(var (zoom,level) in new[]{(1f,0),(.5f,1)})
            {
                var origin=new Vector2(60,100)-new Vector2(0,MathF.Round(2520*zoom));
                viewport.CanvasTransform=new Transform2D(0,new(zoom,zoom),0,origin);
                var seen=new Rect2(-origin/zoom,(Vector2)viewport.Size/zoom);
                AreaRelight.Extra.Clear();
                AreaRelight.Extra.Add(new AreaRelight.Light(seen.GetCenter().X-150,seen.GetCenter().Y-90,1200f,new Color(1f,.8f,.6f)));
                AreaRelight.SetMode(AreaRelight.Mode.Add);
                canvas.AreaTerrainChunksEnabled=true;
                canvas.SetAreaAmbient(new(same,channels));
                canvas.PublishArea(plan,frames,actor.Result.ActorPlan!,actor.Input,cache); canvas.RefreshRelight(); await settle();
                if(canvas.AreaChunkCount<2 || canvas.AreaChunkSplit || canvas.AreaChunkLevel!=level) throw new InvalidOperationException("AREA_OWNER_RELIT_SEAM_WHOLE");
                var whole=Read();
                canvas.SetAreaAmbient(new(same,mixed)); await settle();
                if(!canvas.AreaChunkSplit) throw new InvalidOperationException("AREA_OWNER_RELIT_SEAM_LAYERS");
                var layers=Read();
                // The control: without the apron the neighbourhood stops at the borders again, and the check below must see it.
                Apron(false); await settle(); var cut=Read(); Apron(true); await settle();
                // The reference: the chunks round the view composed into one texture, drawn by one item.
                int x0=(int)Math.Floor(seen.Position.X/AreaTerrainChunks.ChunkSize)-1,x1=(int)Math.Floor(seen.End.X/AreaTerrainChunks.ChunkSize)+1;
                int y0=(int)Math.Floor(seen.Position.Y/AreaTerrainChunks.ChunkSize)-1,y1=(int)Math.Floor(seen.End.Y/AreaTerrainChunks.ChunkSize)+1;
                var side=AreaTerrainChunks.Side(level); int width=(x1-x0+1)*side,height=(y1-y0+1)*side;
                var rgba=new byte[width*height*4];
                for(var y=y0;y<=y1;y++)
                for(var x=x0;x<=x1;x++)
                {
                    if(!chunks.Chunks.Contains((x,y))) continue;
                    var part=chunks.Compose((x,y),level);
                    for(var row=0;row<side;row++) part.AsSpan(row*side*4,side*4).CopyTo(rgba.AsSpan((((y-y0)*side+row)*width+(x-x0)*side)*4));
                }
                using var source=Image.CreateFromData(width,height,false,Image.Format.Rgba8,rgba);
                using var texture=ImageTexture.CreateFromImage(source);
                var item=new AreaDrawItem
                {
                    TextureFilter=CanvasItem.TextureFilterEnum.Nearest,FrameTexture=texture,RelightKind=RelitSurfaceKind.Ground,
                    Ambient=new(lamp.R/255f,lamp.G/255f,lamp.B/255f),AmbientRight=new(lamp.R/255f,lamp.G/255f,lamp.B/255f),
                    Command=AreaTerrainChunks.Command((x0,y0),level) with
                    {
                        Source=new(0,0,width,height),
                        Destination=new(x0*AreaTerrainChunks.ChunkSize,y0*AreaTerrainChunks.ChunkSize,(x1-x0+1)*AreaTerrainChunks.ChunkSize,(y1-y0+1)*AreaTerrainChunks.ChunkSize),
                    },
                };
                canvas.Visible=false; viewport.AddChild(item); await settle();
                var reference=Read();
                AreaRelight.SetMode(AreaRelight.Mode.Off); item.QueueRedraw(); await settle(); var unlit=Read();
                item.Free(); canvas.Visible=true;
                var opaque=Enumerable.Range(0,reference.Length/4).Count(i=>reference[i*4+3]==255);
                int lit=Differing(reference,unlit),atChunks=Differing(reference,whole),atLayers=Differing(reference,layers),control=Differing(reference,cut);
                GD.Print($"ARC-RENDER-3451 relit ground seams zoom={zoom} pixels={opaque} litByRelight={lit} differing chunks={atChunks} layers={atLayers} withoutApron={control}");
                if(opaque<1000 || lit<1000 || control==0) throw new InvalidOperationException("AREA_OWNER_RELIT_SEAM_VACUOUS");
                if(atChunks!=0 || atLayers!=0) throw new InvalidOperationException($"AREA_OWNER_RELIT_SEAM zoom {zoom} chunks={atChunks} layers={atLayers}");
                views++;
            }
        }
        finally
        {
            canvas.Visible=true; canvas.SetAreaAmbient(null);
            AreaRelight.Extra.Clear(); AreaRelight.OnlyExtra=false; AreaRelight.Strength=wasStrength; AreaRelight.Tuning=wasTuning; AreaRelight.SetMode(wasMode);
            canvas.RefreshRelight(); await settle();
        }
        return views;
    }
}
