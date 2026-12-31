import numpy as np,json,math
AB=[(a,b) for a in range(1,10) for b in range(1,8 if a>1 else 5)]; IX={k:i for i,k in enumerate(AB)}
KAMPF=lambda r:r[0]>=2 and r[1] in(1,2,3,5,6)
BAS=[0,0,5,10,11.5,14,16,17,18]; Q3=(.5,.75,.92)
def reihe(h,n):
    w=sorted(j for j in h if j<=n); h={j:h[j] for j in w}
    for j in w:
        if h[j]==10 and max(h[q] for q in w if q>=j)>10: h[j]=100
    for _ in range(3):
        w=sorted(h); weg=[]
        for a,b,c in zip(w,w[1:],w[2:]):
            if (h[b]<h[c]-3 and h[a]>=h[c]-3) or h[b]>h[a]+3: weg.append(b)
        if not weg: break
        for b in weg: del h[b]
    w=sorted(h); out=[None]*(n+1)
    for j in w: out[j]=h[j]
    for a,b in zip(w,w[1:]):
        kampf=[j for j in range(a,b) if KAMPF(AB[j])]
        if h[a]==h[b]:
            for j in range(a,b): out[j]=h[a]
        elif len(kampf)==1:
            for j in range(a,kampf[0]+1): out[j]=h[a]
            for j in range(kampf[0]+1,b): out[j]=h[b]
        elif not kampf:
            for j in range(a+1,b): out[j]=h[a]
    return out
def zustand(h,lv,n):
    o=reihe(h,n); e=[0.]*3;w=[0.]*3;ser=0.;dm=wd=0.;hp=100.
    for j in range(n+1):
        if o[j] is not None: hp=float(o[j])
        if j==n or not KAMPF(AB[j]) or o[j] is None or o[j+1] is None or o[j]<=0 or o[j+1]>o[j]: continue
        verl=o[j+1]<o[j]; s=-1. if verl else 1.
        for q in range(3): e[q]=e[q]*Q3[q]+s; w[q]=w[q]*Q3[q]+1
        ser=(ser-1 if ser<=0 else -1.) if verl else (ser+1 if ser>=0 else 1.)
        dm*=.7;wd*=.7
        if verl and o[j]>=23 and o[j+1]>0: dm+=(o[j]-o[j+1]-BAS[min(AB[j][0],8)])/3; wd+=1
    l=[lv[j] for j in sorted(lv) if j<=n]; lvl=3.
    if l: lvl=float(l[-1] if len(l)<2 or 0<=l[-1]-l[-2]<=1 else sorted(l[-3:])[len(l[-3:])//2])
    return [1. if hp>0 else 0.,hp,*e,*w,ser,dm,wd,lvl]
def weiche(top4,o0,a0):
    lo=lambda v:math.log(min(max(v,.004),.996)/(1-min(max(v,.004),.996)))
    d=lo(top4)-lo(sum(o0[0][:4]))
    return [1/(1+math.exp(-(lo(sum(a0[s][:4])/a0[s][8])+d))) if min(a0[0][8],a0[1][8])>=300 else None for s in (1,0)]
