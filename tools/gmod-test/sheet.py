import sys,glob,cv2,numpy as np
fs=sorted(sum([glob.glob(a) for a in sys.argv[2:]],[]))
ims=[]
for f in fs:
    i=cv2.imread(f); i=cv2.resize(i,(640,295),interpolation=cv2.INTER_AREA); cv2.putText(i,f.split('/')[-1][:-4].replace('weapon_',''),(6,16),0,.45,(255,255,255),1); ims.append(i)
n=int(__import__('os').environ.get('COL','3'))
while len(ims)%n: ims.append(np.zeros_like(ims[0]))
cv2.imwrite(sys.argv[1],np.vstack([np.hstack(ims[i:i+n]) for i in range(0,len(ims),n)]))
