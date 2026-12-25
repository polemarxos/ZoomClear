# seed.py in.png out.png : SeedVR2 at the size of the picture, same script as the app
import re,sys,subprocess,time
src=open('ZoomClear/Core/SdEngine.vb',encoding='utf-8').read()
fn=re.search(r'"(fn restore\(.*?\n\}\n\n)"',src,re.S).group(1).replace('""','"')
def run(i,o,model='m/seed3b.safetensors'):
    s='# version: 0.0.0\n\n'+fn+f'fn main() {{\n dit = load_dit("{model}")\n vae = load_vae("m/seedvae.safetensors")\n rng = make_rng("cuda", seed = 42)\n embedding = seedvr2::positive_embedding(dit)\n saved0 = restore("{i}","{o}",dit,vae,embedding,rng)\n return {{output_path = saved0}}\n}}\n'
    f=o+'.dgl';open(f,'w').write(s);t=time.time()
    r=subprocess.run(['e/sd-cli','-M','dgl','--script',f,'-v'],capture_output=True,text=True)
    print(o,r.returncode,round(time.time()-t),'s',flush=True)
    if r.returncode: print((r.stdout+r.stderr)[-1500:])
if __name__=='__main__': run(*sys.argv[1:4])
