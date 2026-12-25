import subprocess,sys,time,os
from PIL import Image
sys.path.insert(0,'scripts/quality')
import seed
H='https://huggingface.co/'
F={'nomos.safetensors':'Phips/4xNomos8kSC/resolve/623bdf3d1ec5bccb02548a79eec1b62d32ff86fd/4xNomos8kSC.safetensors',
'seed7b.safetensors':'Comfy-Org/SeedVR2/resolve/a31b4bb015e3c4c5e0f518cfbe071c808e3929ce/diffusion_models/seedvr2_7b_sharp_int8_convrot.safetensors',
'seedvae.safetensors':'Comfy-Org/SeedVR2/resolve/a31b4bb015e3c4c5e0f518cfbe071c808e3929ce/vae/seedvr2_ema_vae_fp16.safetensors',
'noct.safetensors':'Noctaluna/Noct-Q-Uncensored-Qwen-Image-2.1/resolve/a81b9af51120a78e285e57906f2250a2a02080e9/NoctQ_V4_int8_convrot.safetensors',
'qvae.safetensors':'Comfy-Org/Qwen-Image-2.1/resolve/aacf31a6d48e707f352ecba714cee0680da3479b/vae/qwen_image_2.1_vae_bf16.safetensors',
'llm.gguf':'Qwen/Qwen3-VL-8B-Instruct-GGUF/resolve/f982a07559d4a2f6c8744d840bf6fccab30eea96/Qwen3VL-8B-Instruct-Q4_K_M.gguf',
'vision.gguf':'Qwen/Qwen3-VL-8B-Instruct-GGUF/resolve/f982a07559d4a2f6c8744d840bf6fccab30eea96/mmproj-Qwen3VL-8B-Instruct-Q8_0.gguf',
'lightning.safetensors':'lightx2v/Qwen-Image-2.1-Lightning/resolve/6b0a1176327c01522a44276c5da67331a025b6fc/pytorch_lora_weights.safetensors'}
os.makedirs('m',exist_ok=True);os.makedirs('out',exist_ok=True)
def need(*n):
    for f in n:
        if not os.path.exists('m/'+f): subprocess.run(['curl','-sSL','--retry','3','-o','m/'+f,H+F[f]],check=True)
P={'b':'Turn this blurry, compressed photo into a sharp, detailed version of the same photo, with the same content, the same shapes, the same colors and the same framing.',
'm':'Turn this blurry, compressed photo into a crisp macro photograph of the same subject, taken with a professional camera and a sharp lens, with fine natural texture everywhere, the same content, the same shapes, the same colors and the same framing.'}
def noct(i,o,w,h,p):
    need('noct.safetensors','qvae.safetensors','llm.gguf','vision.gguf','lightning.safetensors');t=time.time()
    r=subprocess.run(['e/sd-cli','--diffusion-model','m/noct.safetensors','--vae','m/qvae.safetensors','--llm','m/llm.gguf','--llm_vision','m/vision.gguf','--lora-model-dir','m','-p',P[p]+'<lora:lightning:1>','--cfg-scale','1','--steps','4','--sampling-method','euler','-W',str(w),'-H',str(h),'--seed','42','-r',i,'--params-backend','disk','--vae-tiling','-o',o],capture_output=True,text=True)
    print(o,r.returncode,round(time.time()-t),flush=True)
    if r.returncode: print((r.stdout+r.stderr)[-2000:])
def sr(i,o,w,h):
    need('seed7b.safetensors','seedvae.safetensors');Image.open(i).convert('RGB').resize((w,h),3).save('out/tmp.png');seed.run('out/tmp.png',o,'m/seed7b.safetensors')
A='tests/photos/eyes-384.png';D='tests/photos/redrawn.png'
j=sys.argv[1]
if j=='final2': sr(D,'out/final2.png',768,768)
if j=='final3': sr(D,'out/final3.png',1152,1152)
if j=='source2': sr(A,'out/source2.png',768,768)
if j[:4]=='tile':
    Image.open(D).convert('RGB').crop((20,90,212,282)).resize((384,384),3).save('out/tile-in.png');noct('out/tile-in.png',f'out/{j}.png',384,384,j[4]);sr(f'out/{j}.png',f'out/{j}-seed.png',768,768)
if j=='firstm': noct(A,'out/firstm.png',384,384,'m');sr('out/firstm.png','out/firstm-seed.png',768,768)
if j=='big': Image.open(A).convert('RGB').resize((576,576),3).save('out/big-in.png');noct('out/big-in.png','out/big.png',576,576,'b');sr('out/big.png','out/big-seed.png',864,864)
